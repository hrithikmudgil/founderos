// Command server runs matching-network: HTTP API on HTTP_PORT (8085), the identity.profile-updated.v1
// consumer and the start-up migrations.
package main

import (
	"context"
	"errors"
	"fmt"
	"log/slog"
	"net/http"
	"os"
	"os/signal"
	"strconv"
	"syscall"
	"time"

	"github.com/jackc/pgx/v5/pgxpool"

	"github.com/hrithikmudgil/founderos/services/matching-network/internal/api"
	"github.com/hrithikmudgil/founderos/services/matching-network/internal/config"
	"github.com/hrithikmudgil/founderos/services/matching-network/internal/events"
	"github.com/hrithikmudgil/founderos/services/matching-network/internal/matching"
	"github.com/hrithikmudgil/founderos/services/matching-network/internal/projection"
	"github.com/hrithikmudgil/founderos/services/matching-network/internal/store"
)

// ServiceName is the event producer name and the consumer queue name.
const ServiceName = "matching-network"

func main() {
	log := newLogger()
	if err := run(log); err != nil {
		log.Error("matching-network stopped", "error", err.Error())
		os.Exit(1)
	}
}

// newLogger writes structured JSON to stdout with UTC timestamps.
func newLogger() *slog.Logger {
	h := slog.NewJSONHandler(os.Stdout, &slog.HandlerOptions{
		ReplaceAttr: func(_ []string, a slog.Attr) slog.Attr {
			if a.Key == slog.TimeKey && a.Value.Kind() == slog.KindTime {
				a.Value = slog.TimeValue(a.Value.Time().UTC())
			}
			return a
		},
	})
	return slog.New(h).With("service", ServiceName)
}

func run(log *slog.Logger) error {
	cfg, err := config.Load(os.Getenv)
	if err != nil {
		return err
	}
	ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt, syscall.SIGTERM)
	defer stop()

	pool, err := pgxpool.New(ctx, cfg.DBConnection)
	if err != nil {
		return fmt.Errorf("database configuration: %w", err)
	}
	defer pool.Close()
	if err := migrateWithRetry(ctx, log, pool); err != nil {
		return err
	}
	db := store.New(pool)

	broker := events.NewConnection(cfg.RabbitMQURL)
	defer broker.Close()
	dispatcher := events.NewInboxDispatcher(pool).
		On(projection.ProfileUpdatedType, projection.HandleProfileUpdated(time.Now))
	consumer := events.NewConsumer(broker, ServiceName, dispatcher, log)
	consumerDone := make(chan struct{})
	go func() {
		defer close(consumerDone)
		consumer.Run(ctx)
	}()

	handler := api.NewRouter(api.Deps{
		Log:      log,
		Auth:     api.NewAuthenticator(cfg.JWT),
		Profiles: db,
		Weights:  matching.DefaultInvestorWeights,
		Ready: []api.Check{
			{Name: "database", Run: db.Ping},
			{Name: "rabbitmq", Run: func(context.Context) error {
				if !broker.IsOpen() {
					return errors.New("broker connection is closed")
				}
				return nil
			}},
		},
	})
	srv := &http.Server{
		Addr:              ":" + strconv.Itoa(cfg.HTTPPort),
		Handler:           handler,
		ReadHeaderTimeout: 10 * time.Second,
	}
	serveErr := make(chan error, 1)
	go func() {
		log.Info("listening", "port", cfg.HTTPPort)
		serveErr <- srv.ListenAndServe()
	}()

	select {
	case err := <-serveErr:
		if !errors.Is(err, http.ErrServerClosed) {
			stop()
			<-consumerDone
			return err
		}
	case <-ctx.Done():
	}
	log.Info("shutting down")
	shutdownCtx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()
	err = srv.Shutdown(shutdownCtx)
	<-consumerDone
	return err
}

// migrateWithRetry applies migrations, retrying for about a minute while PostgreSQL starts (like the
// .NET services).
func migrateWithRetry(ctx context.Context, log *slog.Logger, pool *pgxpool.Pool) error {
	deadline := time.Now().Add(60 * time.Second)
	for attempt := 1; ; attempt++ {
		applied, err := store.Migrate(ctx, pool)
		if err == nil {
			log.Info("migrations up to date", "applied", applied)
			return nil
		}
		if time.Now().After(deadline) || ctx.Err() != nil {
			return fmt.Errorf("apply migrations: %w", err)
		}
		log.Warn("database not ready; retrying migrations", "attempt", attempt, "error", err.Error())
		select {
		case <-ctx.Done():
			return ctx.Err()
		case <-time.After(3 * time.Second):
		}
	}
}
