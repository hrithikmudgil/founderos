package api

import (
	"context"
	"log/slog"
	"net/http"
	"regexp"
	"strconv"
	"time"

	"github.com/go-chi/chi/v5"
	"github.com/google/uuid"

	"github.com/hrithikmudgil/founderos/services/matching-network/internal/observability"
)

// CorrelationHeader is the header the gateway sets and every service copies into logs and events.
const CorrelationHeader = "X-Correlation-Id"

// Same rule as Founderos.Common CorrelationId.IsValid.
var correlationPattern = regexp.MustCompile(`^[A-Za-z0-9._:-]{1,128}$`)

type ctxKey int

const (
	correlationKey ctxKey = iota
	principalKey
)

// CorrelationIDFrom returns the request's correlation id ("" outside a request).
func CorrelationIDFrom(ctx context.Context) string {
	id, _ := ctx.Value(correlationKey).(string)
	return id
}

// correlation reads X-Correlation-Id (or creates a UUID when it is missing or invalid), echoes it on
// the response and stores it in the request context.
func correlation(next http.Handler) http.Handler {
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		id := r.Header.Get(CorrelationHeader)
		if !correlationPattern.MatchString(id) {
			id = uuid.NewString()
		}
		r.Header.Set(CorrelationHeader, id)
		w.Header().Set(CorrelationHeader, id)
		next.ServeHTTP(w, r.WithContext(context.WithValue(r.Context(), correlationKey, id)))
	})
}

// statusRecorder captures the status code for logs and metrics.
type statusRecorder struct {
	http.ResponseWriter
	status int
}

func (s *statusRecorder) WriteHeader(code int) {
	if s.status == 0 {
		s.status = code
	}
	s.ResponseWriter.WriteHeader(code)
}

func (s *statusRecorder) Write(b []byte) (int, error) {
	if s.status == 0 {
		s.status = http.StatusOK
	}
	return s.ResponseWriter.Write(b)
}

// observe logs one JSON line per request (with the correlation id) and records the request metrics.
// It also turns a panic into a problem+json 500 without internal details.
func observe(log *slog.Logger) func(http.Handler) http.Handler {
	return func(next http.Handler) http.Handler {
		return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
			start := time.Now()
			rec := &statusRecorder{ResponseWriter: w}
			inProgress := observability.HTTPRequestsInProgress.WithLabelValues(r.Method)
			inProgress.Inc()
			defer func() {
				inProgress.Dec()
				if v := recover(); v != nil {
					log.Error("unhandled panic", "correlationId", CorrelationIDFrom(r.Context()), "panic", v)
					if rec.status == 0 {
						writeProblem(rec, r, http.StatusInternalServerError, "An error occurred while processing your request.", "")
					}
				}
				status := rec.status
				if status == 0 {
					status = http.StatusOK
				}
				endpoint := chi.RouteContext(r.Context()).RoutePattern()
				if endpoint == "" {
					endpoint = "unmatched"
				}
				elapsed := time.Since(start)
				observability.HTTPRequestDuration.WithLabelValues(r.Method, endpoint, strconv.Itoa(status)).Observe(elapsed.Seconds())
				if r.URL.Path == "/healthz" || r.URL.Path == "/readyz" || r.URL.Path == "/metrics" {
					return // probes and scrapes would drown the log
				}
				log.Info("request",
					"correlationId", CorrelationIDFrom(r.Context()),
					"method", r.Method, "path", r.URL.Path, "endpoint", endpoint,
					"status", status, "durationMs", float64(elapsed.Microseconds())/1000)
			}()
			next.ServeHTTP(rec, r)
		})
	}
}
