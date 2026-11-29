// Package integration holds tests against a real PostgreSQL (FOUNDEROS_TEST_DATABASE_URL) and RabbitMQ
// (FOUNDEROS_TEST_RABBITMQ_URL). Without the variables the tests are skipped, like the .NET broker tests.
package integration

import (
	"context"
	"encoding/json"
	"errors"
	"io"
	"log/slog"
	"os"
	"testing"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgxpool"
	amqp "github.com/rabbitmq/amqp091-go"

	"github.com/hrithikmudgil/founderos/services/matching-network/internal/config"
	"github.com/hrithikmudgil/founderos/services/matching-network/internal/events"
	"github.com/hrithikmudgil/founderos/services/matching-network/internal/matching"
	"github.com/hrithikmudgil/founderos/services/matching-network/internal/projection"
	"github.com/hrithikmudgil/founderos/services/matching-network/internal/store"
)

// newPool connects to FOUNDEROS_TEST_DATABASE_URL with a fresh schema on the search path, so every
// test starts empty and runs the real migrations. The schema is dropped afterwards.
func newPool(t *testing.T) *pgxpool.Pool {
	t.Helper()
	raw := os.Getenv("FOUNDEROS_TEST_DATABASE_URL")
	if raw == "" {
		t.Skip("FOUNDEROS_TEST_DATABASE_URL is not set")
	}
	connString, err := config.ToPgxConnString(raw)
	if err != nil {
		t.Fatal(err)
	}
	ctx := context.Background()
	schema := "it_" + uuid.NewString()[:8]

	admin, err := pgx.Connect(ctx, connString)
	if err != nil {
		t.Fatal(err)
	}
	if _, err := admin.Exec(ctx, "CREATE SCHEMA "+schema); err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() {
		_, _ = admin.Exec(context.Background(), "DROP SCHEMA "+schema+" CASCADE")
		_ = admin.Close(context.Background())
	})

	cfg, err := pgxpool.ParseConfig(connString)
	if err != nil {
		t.Fatal(err)
	}
	cfg.ConnConfig.RuntimeParams["search_path"] = schema
	pool, err := pgxpool.NewWithConfig(ctx, cfg)
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(pool.Close)

	applied, err := store.Migrate(ctx, pool)
	if err != nil || len(applied) == 0 {
		t.Fatalf("migrate: %v %v", applied, err)
	}
	again, err := store.Migrate(ctx, pool)
	if err != nil || len(again) != 0 {
		t.Fatalf("second migrate must apply nothing: %v %v", again, err)
	}
	return pool
}

func profileEvent(t *testing.T, userID uuid.UUID, sector string, updatedAt time.Time) events.Envelope {
	t.Helper()
	tenant := uuid.NewString()
	data := map[string]any{
		"userId": userID.String(), "role": "Founder", "displayName": "Asha Verma", "city": "Rohtak",
		"sector": sector, "stage": "mvp", "offers": []string{"IoT"}, "asks": []string{"GST"},
		"sectors": []string{}, "stages": []string{}, "geographies": []string{},
		"completeness": 90, "updatedAt": updatedAt.Format(time.RFC3339Nano),
	}
	e, err := events.New(projection.ProfileUpdatedType, "identity-profile", "it-"+uuid.NewString()[:8], &tenant, data, updatedAt)
	if err != nil {
		t.Fatal(err)
	}
	return e
}

func count(t *testing.T, pool *pgxpool.Pool, sql string, args ...any) int {
	t.Helper()
	var n int
	if err := pool.QueryRow(context.Background(), sql, args...).Scan(&n); err != nil {
		t.Fatal(err)
	}
	return n
}

func TestInboxDeduplicatesAndKeepsNewestProfile(t *testing.T) {
	pool := newPool(t)
	ctx := context.Background()
	d := events.NewInboxDispatcher(pool).On(projection.ProfileUpdatedType, projection.HandleProfileUpdated(time.Now))
	s := store.New(pool)

	user := uuid.New()
	t0 := time.Date(2026, 11, 29, 9, 0, 0, 0, time.UTC)
	first := profileEvent(t, user, "AgriTech", t0)

	if res, err := d.Dispatch(ctx, first); res != events.Handled || err != nil {
		t.Fatalf("first delivery: %v %v", res, err)
	}
	if res, err := d.Dispatch(ctx, first); res != events.Duplicate || err != nil {
		t.Fatalf("redelivery: %v %v", res, err)
	}
	if n := count(t, pool, "SELECT count(*) FROM processed_events WHERE event_id = $1", first.ID); n != 1 {
		t.Fatalf("processed_events rows: %d", n)
	}

	// An older update (new event id) arriving late must not overwrite the newer row.
	older := profileEvent(t, user, "OldSector", t0.Add(-time.Hour))
	if res, err := d.Dispatch(ctx, older); res != events.Handled || err != nil {
		t.Fatalf("older: %v %v", res, err)
	}
	p, ok, err := s.GetProfile(ctx, user)
	if err != nil || !ok || *p.Sector != "AgriTech" {
		t.Fatalf("older event overwrote the profile: %+v %v %v", p, ok, err)
	}

	newer := profileEvent(t, user, "ClimateTech", t0.Add(time.Hour))
	if res, err := d.Dispatch(ctx, newer); res != events.Handled || err != nil {
		t.Fatalf("newer: %v %v", res, err)
	}
	p, _, _ = s.GetProfile(ctx, user)
	if *p.Sector != "ClimateTech" || p.TenantID == nil || len(p.Offers) != 1 || p.Sectors == nil {
		t.Fatalf("newer event not applied: %+v", p)
	}
	if n := count(t, pool, "SELECT count(*) FROM profiles"); n != 1 {
		t.Fatalf("profiles rows: %d", n)
	}
}

func TestFailedHandlerLeavesNoTrace(t *testing.T) {
	pool := newPool(t)
	ctx := context.Background()
	boom := errors.New("boom")
	calls := 0
	d := events.NewInboxDispatcher(pool).On(projection.ProfileUpdatedType,
		func(ctx context.Context, tx pgx.Tx, e events.Envelope) error {
			calls++
			if err := projection.HandleProfileUpdated(time.Now)(ctx, tx, e); err != nil {
				return err
			}
			if calls == 1 {
				return boom // after the upsert: everything must roll back
			}
			return nil
		})
	e := profileEvent(t, uuid.New(), "AgriTech", time.Now())
	if res, err := d.Dispatch(ctx, e); res != events.Failed || !errors.Is(err, boom) {
		t.Fatalf("got %v %v", res, err)
	}
	if count(t, pool, "SELECT count(*) FROM processed_events") != 0 || count(t, pool, "SELECT count(*) FROM profiles") != 0 {
		t.Fatal("a failed handler must roll back both the inbox row and the projection")
	}
	if res, err := d.Dispatch(ctx, e); res != events.Handled || err != nil {
		t.Fatalf("retry after failure: %v %v", res, err)
	}

	// Data that breaks the schema fails (and would be dead-lettered on redelivery by the consumer).
	bad := e
	bad.ID = uuid.New()
	bad.Data = json.RawMessage(`{"userId":"not-a-uuid","role":"Founder","displayName":"A","updatedAt":"2026-11-29T00:00:00Z"}`)
	if res, err := d.Dispatch(ctx, bad); res != events.Failed || err == nil {
		t.Fatalf("bad data: %v %v", res, err)
	}
}

func TestListByRoleFeedsRanking(t *testing.T) {
	pool := newPool(t)
	ctx := context.Background()
	s := store.New(pool)
	now := time.Now().UTC()
	put := func(p matching.Profile) {
		if err := pgx.BeginFunc(ctx, pool, func(tx pgx.Tx) error {
			_, err := store.UpsertProfile(ctx, tx, p, uuid.New(), now)
			return err
		}); err != nil {
			t.Fatal(err)
		}
	}
	city, sector, stage := "Rohtak", "AgriTech", "mvp"
	founder := matching.Profile{UserID: uuid.New(), Role: "Founder", DisplayName: "F", City: &city, Sector: &sector, Stage: &stage, UpdatedAt: now}
	inv := matching.Profile{UserID: uuid.New(), Role: "Investor", DisplayName: "I", Sectors: []string{"agritech"},
		Stages: []string{"seed"}, Geographies: []string{"rohtak"}, Completeness: 80, UpdatedAt: now}
	put(founder)
	put(inv)

	got, err := s.ListByRole(ctx, "Investor")
	if err != nil || len(got) != 1 || got[0].UserID != inv.UserID || len(got[0].Geographies) != 1 || got[0].Offers == nil {
		t.Fatalf("ListByRole: %+v %v", got, err)
	}
	ranked := matching.RankInvestors(founder, got, matching.DefaultInvestorWeights)
	if len(ranked) != 1 || ranked[0].Score != 70 {
		t.Fatalf("ranked %+v", ranked)
	}
	if _, ok, err := s.GetProfile(ctx, uuid.New()); ok || err != nil {
		t.Fatalf("unknown user: %v %v", ok, err)
	}
}

// TestRoundTripThroughRabbitMQ publishes with the Go publisher (same properties as the .NET one),
// consumes with the idempotent consumer, re-publishes the same event id, and sends an invalid body
// that must land in <queue>.dlq.
func TestRoundTripThroughRabbitMQ(t *testing.T) {
	url := os.Getenv("FOUNDEROS_TEST_RABBITMQ_URL")
	if url == "" {
		t.Skip("FOUNDEROS_TEST_RABBITMQ_URL is not set")
	}
	pool := newPool(t)
	ctx, cancel := context.WithTimeout(context.Background(), 30*time.Second)
	defer cancel()

	queue := "matching-network-it-" + uuid.NewString()[:8]
	conn := events.NewConnection(url)
	defer conn.Close()

	processed := make(chan events.Result, 8)
	inner := events.NewInboxDispatcher(pool).On(projection.ProfileUpdatedType, projection.HandleProfileUpdated(time.Now))
	consumer := events.NewConsumer(conn, queue, recordingDispatcher{inner, processed}, slog.New(slog.NewJSONHandler(io.Discard, nil)))
	runCtx, stopConsumer := context.WithCancel(ctx)
	done := make(chan struct{})
	go func() { defer close(done); consumer.Run(runCtx) }()
	defer func() { stopConsumer(); <-done; cleanupQueues(t, url, queue) }()

	waitForQueue(t, ctx, url, queue)

	pub := events.NewPublisher(conn)
	e := profileEvent(t, uuid.New(), "AgriTech", time.Now())
	for i := 0; i < 2; i++ {
		if err := pub.Publish(ctx, e); err != nil {
			t.Fatal(err)
		}
	}
	want := []events.Result{events.Handled, events.Duplicate}
	for _, w := range want {
		select {
		case got := <-processed:
			if got != w {
				t.Fatalf("got %v, want %v", got, w)
			}
		case <-ctx.Done():
			t.Fatal("timed out waiting for the consumer")
		}
	}
	if n := count(t, pool, "SELECT count(*) FROM profiles WHERE last_event_id = $1", e.ID); n != 1 {
		t.Fatalf("profile rows for the event: %d", n)
	}

	// Invalid body: rejected without requeue, so it goes to the dead-letter queue.
	ch := openChannel(t, url)
	defer ch.Close()
	if err := ch.PublishWithContext(ctx, events.Exchange, projection.ProfileUpdatedType, false, false,
		amqp.Publishing{ContentType: "application/json", Body: []byte(`{"id":"nope"}`)}); err != nil {
		t.Fatal(err)
	}
	deadline := time.Now().Add(10 * time.Second)
	for {
		q, err := ch.QueueDeclarePassive(queue+".dlq", true, false, false, false, nil)
		if err != nil {
			t.Fatal(err)
		}
		if q.Messages == 1 {
			break
		}
		if time.Now().After(deadline) {
			t.Fatalf("dead-letter queue has %d messages, want 1", q.Messages)
		}
		time.Sleep(100 * time.Millisecond)
	}
}

type recordingDispatcher struct {
	inner events.Dispatcher
	out   chan<- events.Result
}

func (r recordingDispatcher) Dispatch(ctx context.Context, e events.Envelope) (events.Result, error) {
	res, err := r.inner.Dispatch(ctx, e)
	r.out <- res
	return res, err
}

func (r recordingDispatcher) EventTypes() []string { return r.inner.EventTypes() }

func openChannel(t *testing.T, url string) *amqp.Channel {
	t.Helper()
	c, err := amqp.Dial(url)
	if err != nil {
		t.Fatal(err)
	}
	t.Cleanup(func() { _ = c.Close() })
	ch, err := c.Channel()
	if err != nil {
		t.Fatal(err)
	}
	return ch
}

// waitForQueue waits until the consumer has declared and bound its queue.
func waitForQueue(t *testing.T, ctx context.Context, url, queue string) {
	t.Helper()
	for {
		ch := openChannel(t, url)
		q, err := ch.QueueDeclarePassive(queue, true, false, false, false, nil)
		_ = ch.Close()
		if err == nil && q.Consumers > 0 {
			return
		}
		select {
		case <-ctx.Done():
			t.Fatalf("queue %s never got a consumer", queue)
		case <-time.After(100 * time.Millisecond):
		}
	}
}

func cleanupQueues(t *testing.T, url, queue string) {
	ch := openChannel(t, url)
	defer ch.Close()
	_, _ = ch.QueueDelete(queue, false, false, false)
	_, _ = ch.QueueDelete(queue+".dlq", false, false, false)
}
