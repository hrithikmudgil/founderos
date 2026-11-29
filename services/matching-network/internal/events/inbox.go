package events

import (
	"context"
	"fmt"
	"sort"
	"time"

	"github.com/jackc/pgx/v5"
)

// Result says what happened to a consumed event. The values are the `result` label of
// founderos_events_consumed_total, the same as in the .NET services.
type Result string

const (
	Handled   Result = "handled"   // the handler ran and its changes were committed
	Duplicate Result = "duplicate" // the event id was already processed; nothing ran
	Ignored   Result = "ignored"   // no handler is registered for the event type
	Failed    Result = "failed"    // the handler or the commit failed (metrics only)
	Invalid   Result = "invalid"   // the body is not a valid envelope (metrics only)
)

// Handler applies one event inside the transaction that also records the event id. It must use tx
// for every database change and must not commit or roll back.
type Handler func(ctx context.Context, tx pgx.Tx, e Envelope) error

// Dispatcher routes an event to its handler exactly once per event id.
type Dispatcher interface {
	Dispatch(ctx context.Context, e Envelope) (Result, error)
	EventTypes() []string
}

// TxStarter is satisfied by *pgxpool.Pool and *pgx.Conn.
type TxStarter interface {
	Begin(ctx context.Context) (pgx.Tx, error)
}

// InboxDispatcher is the idempotent consumer: the processed_events row and the handler's changes
// commit in one transaction, so a redelivered event id is skipped. The insert comes first, so a second
// consumer handling the same id at the same time waits on the row lock and then sees a duplicate.
// Table processed_events (event_id uuid primary key, type, processed_at) matches the .NET inbox.
type InboxDispatcher struct {
	db       TxStarter
	handlers map[string]Handler
	now      func() time.Time
}

// NewInboxDispatcher returns a dispatcher with no handlers; add them with On.
func NewInboxDispatcher(db TxStarter) *InboxDispatcher {
	return &InboxDispatcher{db: db, handlers: map[string]Handler{}, now: time.Now}
}

// On routes eventType to h. It panics on an invalid or duplicate type (a programming error).
func (d *InboxDispatcher) On(eventType string, h Handler) *InboxDispatcher {
	if !IsValidType(eventType) {
		panic(fmt.Sprintf("events: invalid event type %q", eventType))
	}
	if _, ok := d.handlers[eventType]; ok {
		panic(fmt.Sprintf("events: a handler for %q is already registered", eventType))
	}
	d.handlers[eventType] = h
	return d
}

// EventTypes returns the registered types, sorted (the queue's binding keys).
func (d *InboxDispatcher) EventTypes() []string {
	types := make([]string, 0, len(d.handlers))
	for t := range d.handlers {
		types = append(types, t)
	}
	sort.Strings(types)
	return types
}

// Dispatch runs the handler for e unless e.ID was processed before.
func (d *InboxDispatcher) Dispatch(ctx context.Context, e Envelope) (res Result, err error) {
	h, ok := d.handlers[e.Type]
	if !ok {
		return Ignored, nil
	}
	tx, err := d.db.Begin(ctx)
	if err != nil {
		return Failed, fmt.Errorf("begin transaction: %w", err)
	}
	defer func() {
		if err != nil || res != Handled {
			_ = tx.Rollback(context.WithoutCancel(ctx))
		}
	}()

	tag, err := tx.Exec(ctx,
		`INSERT INTO processed_events (event_id, type, processed_at) VALUES ($1, $2, $3)
		 ON CONFLICT (event_id) DO NOTHING`,
		e.ID, e.Type, d.now().UTC())
	if err != nil {
		return Failed, fmt.Errorf("record event id: %w", err)
	}
	if tag.RowsAffected() == 0 {
		return Duplicate, nil
	}
	if err := h(ctx, tx, e); err != nil {
		return Failed, err
	}
	if err := tx.Commit(ctx); err != nil {
		return Failed, fmt.Errorf("commit: %w", err)
	}
	return Handled, nil
}
