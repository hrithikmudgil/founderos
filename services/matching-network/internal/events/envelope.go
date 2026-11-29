// Package events is the Go side of the FounderOS event contract (contracts/events). It reads and writes
// the same envelope as the .NET services (services/_shared, Founderos.Common.Events.EventEnvelope),
// consumes a durable RabbitMQ queue with the same topology and failure rules, and de-duplicates
// consumed events by id in the service's own database (processed_events).
package events

import (
	"bytes"
	"encoding/json"
	"errors"
	"fmt"
	"regexp"
	"strings"
	"time"

	"github.com/google/uuid"
)

// Exchange is the topic exchange for every event; the routing key equals the event type.
const Exchange = "founderos.events"

// DeadLetterExchange receives messages a consumer gave up on (one <queue>.dlq per consumer queue).
const DeadLetterExchange = "founderos.events.dlx"

// typePattern is the same pattern as contracts/events/envelope.schema.json.
var typePattern = regexp.MustCompile(`^[a-z][a-z0-9-]*\.[a-z][a-z0-9-]*\.v[0-9]+$`)

// ErrInvalidEnvelope wraps every reason a message body is not a valid envelope.
var ErrInvalidEnvelope = errors.New("invalid event envelope")

// Envelope is the wrapper of every event on founderos.events (contracts/events/envelope.schema.json).
// TenantID is always written, as null when absent, like the .NET envelope.
type Envelope struct {
	ID            uuid.UUID       `json:"id"`
	Type          string          `json:"type"`
	OccurredAt    time.Time       `json:"occurredAt"`
	Producer      string          `json:"producer"`
	CorrelationID string          `json:"correlationId"`
	TenantID      *string         `json:"tenantId"`
	Data          json.RawMessage `json:"data"`
}

// IsValidType reports whether t follows <producer>.<event-name>.v<major>.
func IsValidType(t string) bool { return typePattern.MatchString(t) }

// New creates an envelope with a fresh id. data is marshalled with encoding/json and must be a JSON
// object; give optional fields `omitempty` so nulls are omitted, as the contract requires.
func New(eventType, producer, correlationID string, tenantID *string, data any, occurredAt time.Time) (Envelope, error) {
	if !IsValidType(eventType) {
		return Envelope{}, fmt.Errorf("event type %q must look like <producer>.<event-name>.v<major>", eventType)
	}
	if strings.TrimSpace(producer) == "" {
		return Envelope{}, errors.New("event producer is empty")
	}
	if strings.TrimSpace(correlationID) == "" {
		return Envelope{}, errors.New("event correlation id is empty")
	}
	raw, err := json.Marshal(data)
	if err != nil {
		return Envelope{}, fmt.Errorf("marshal event data: %w", err)
	}
	if !isObject(raw) {
		return Envelope{}, errors.New("event data must marshal to a JSON object")
	}
	return Envelope{
		ID:            uuid.New(),
		Type:          eventType,
		OccurredAt:    occurredAt.UTC(),
		Producer:      producer,
		CorrelationID: correlationID,
		TenantID:      tenantID,
		Data:          raw,
	}, nil
}

// Marshal returns the message body. Times are RFC 3339 in UTC; ids are lower-case UUIDs.
func (e Envelope) Marshal() ([]byte, error) {
	return json.Marshal(e)
}

// wireEnvelope distinguishes absent fields from empty ones while parsing.
type wireEnvelope struct {
	ID            *string         `json:"id"`
	Type          *string         `json:"type"`
	OccurredAt    *string         `json:"occurredAt"`
	Producer      *string         `json:"producer"`
	CorrelationID *string         `json:"correlationId"`
	TenantID      *string         `json:"tenantId"`
	Data          json.RawMessage `json:"data"`
}

// Parse decodes and checks a message body with the same rules as the .NET EventEnvelope.Parse:
// required fields present, id a non-empty UUID, type matching the pattern, producer not blank,
// data a JSON object. Unknown top-level fields are ignored. Errors wrap ErrInvalidEnvelope.
func Parse(body []byte) (Envelope, error) {
	var w wireEnvelope
	dec := json.NewDecoder(bytes.NewReader(body))
	if err := dec.Decode(&w); err != nil {
		return Envelope{}, invalid("body is not a JSON object: %v", err)
	}
	if dec.More() {
		return Envelope{}, invalid("trailing data after the envelope")
	}
	if w.ID == nil {
		return Envelope{}, invalid("id is missing")
	}
	id, err := uuid.Parse(*w.ID)
	if err != nil || id == uuid.Nil {
		return Envelope{}, invalid("id %q is not a non-empty UUID", *w.ID)
	}
	if w.Type == nil || !IsValidType(*w.Type) {
		return Envelope{}, invalid("type is missing or not <producer>.<event-name>.v<major>")
	}
	if w.OccurredAt == nil {
		return Envelope{}, invalid("occurredAt is missing")
	}
	occurred, err := time.Parse(time.RFC3339Nano, *w.OccurredAt)
	if err != nil {
		return Envelope{}, invalid("occurredAt %q is not an RFC 3339 date-time", *w.OccurredAt)
	}
	if w.Producer == nil || strings.TrimSpace(*w.Producer) == "" {
		return Envelope{}, invalid("producer is missing or empty")
	}
	if w.CorrelationID == nil {
		return Envelope{}, invalid("correlationId is missing")
	}
	if !isObject(w.Data) {
		return Envelope{}, invalid("data is missing or not a JSON object")
	}
	return Envelope{
		ID:            id,
		Type:          *w.Type,
		OccurredAt:    occurred.UTC(),
		Producer:      *w.Producer,
		CorrelationID: *w.CorrelationID,
		TenantID:      w.TenantID,
		Data:          w.Data,
	}, nil
}

// DecodeData unmarshals Data into v (unknown fields are ignored, so new optional fields are compatible).
func (e Envelope) DecodeData(v any) error {
	if err := json.Unmarshal(e.Data, v); err != nil {
		return fmt.Errorf("event %s (%s): decode data: %w", e.ID, e.Type, err)
	}
	return nil
}

func isObject(raw json.RawMessage) bool {
	trimmed := bytes.TrimSpace(raw)
	return len(trimmed) > 0 && trimmed[0] == '{'
}

func invalid(format string, args ...any) error {
	return fmt.Errorf("%w: %s", ErrInvalidEnvelope, fmt.Sprintf(format, args...))
}

// Timestamp is a time.Time for event data. Use it instead of time.Time: the .NET serializer escapes
// "+" as \u002B inside strings ("2026-11-29T10:26:34.56+00:00" arrives as "...\u002B00:00"), and
// before Go 1.27 time.Time.UnmarshalJSON parses the raw bytes without unescaping them (Go 1.27
// handles escapes). Timestamp decodes the JSON string first, so it works on every version.
type Timestamp struct{ time.Time }

// UnmarshalJSON accepts an RFC 3339 date-time string, with any JSON escapes.
func (t *Timestamp) UnmarshalJSON(b []byte) error {
	if string(b) == "null" {
		t.Time = time.Time{}
		return nil
	}
	var s string
	if err := json.Unmarshal(b, &s); err != nil {
		return fmt.Errorf("timestamp is not a string: %w", err)
	}
	parsed, err := time.Parse(time.RFC3339Nano, s)
	if err != nil {
		return fmt.Errorf("timestamp %q is not an RFC 3339 date-time", s)
	}
	t.Time = parsed
	return nil
}

// MarshalJSON writes RFC 3339 in UTC.
func (t Timestamp) MarshalJSON() ([]byte, error) {
	return json.Marshal(t.Time.UTC().Format(time.RFC3339Nano))
}
