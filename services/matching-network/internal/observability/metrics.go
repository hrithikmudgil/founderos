// Package observability holds the Prometheus metrics of the service. Names and labels follow the
// .NET services (Founderos.Common.Observability and prometheus-net), so one Grafana dashboard (C-04)
// can query every service the same way.
package observability

import (
	"github.com/prometheus/client_golang/prometheus"
	"github.com/prometheus/client_golang/prometheus/promauto"
)

var (
	// EventsConsumed counts consumed events by type and result
	// (handled, duplicate, ignored, failed, invalid).
	EventsConsumed = promauto.NewCounterVec(prometheus.CounterOpts{
		Name: "founderos_events_consumed_total",
		Help: "Consumed events by result (handled, duplicate, ignored, failed, invalid).",
	}, []string{"type", "result"})

	// EventsPublished counts events confirmed by the broker.
	EventsPublished = promauto.NewCounterVec(prometheus.CounterOpts{
		Name: "founderos_events_published_total",
		Help: "Events published to the broker and confirmed.",
	}, []string{"type"})

	// HTTPRequestDuration has the same name as prometheus-net's histogram; `endpoint` is the route
	// pattern (for example /api/matching/investors), never the raw path.
	HTTPRequestDuration = promauto.NewHistogramVec(prometheus.HistogramOpts{
		Name:    "http_request_duration_seconds",
		Help:    "Duration of HTTP requests by method, route pattern and status code.",
		Buckets: prometheus.DefBuckets,
	}, []string{"method", "endpoint", "code"})

	// HTTPRequestsInProgress mirrors prometheus-net's gauge.
	HTTPRequestsInProgress = promauto.NewGaugeVec(prometheus.GaugeOpts{
		Name: "http_requests_in_progress",
		Help: "HTTP requests being processed.",
	}, []string{"method"})
)
