package events

import (
	"context"
	"errors"
	"io"
	"log/slog"
	"os"
	"path/filepath"
	"testing"

	amqp "github.com/rabbitmq/amqp091-go"
)

// fakeAck records how a delivery was settled.
type fakeAck struct {
	acked, nacked, rejected bool
	requeue                 bool
}

func (f *fakeAck) Ack(uint64, bool) error { f.acked = true; return nil }
func (f *fakeAck) Nack(_ uint64, _ bool, requeue bool) error {
	f.nacked, f.requeue = true, requeue
	return nil
}
func (f *fakeAck) Reject(_ uint64, requeue bool) error {
	f.rejected, f.requeue = true, requeue
	return nil
}

type fakeDispatcher struct {
	result Result
	err    error
	calls  int
}

func (f *fakeDispatcher) Dispatch(context.Context, Envelope) (Result, error) {
	f.calls++
	return f.result, f.err
}
func (f *fakeDispatcher) EventTypes() []string { return []string{"identity.profile-updated.v1"} }

func exampleBody(t *testing.T) []byte {
	t.Helper()
	b, err := os.ReadFile(filepath.Join(contractsDir, "examples", "identity.profile-updated.v1.json"))
	if err != nil {
		t.Fatal(err)
	}
	return b
}

func TestHandleSettlesDeliveries(t *testing.T) {
	quiet := slog.New(slog.NewJSONHandler(io.Discard, nil))
	cases := []struct {
		name        string
		body        []byte
		redelivered bool
		result      Result
		err         error
		want        fakeAck
		dispatched  bool
	}{
		{name: "handled is acked", result: Handled, want: fakeAck{acked: true}, dispatched: true},
		{name: "duplicate is acked", result: Duplicate, want: fakeAck{acked: true}, dispatched: true},
		{name: "ignored is acked", result: Ignored, want: fakeAck{acked: true}, dispatched: true},
		{name: "first failure is requeued once", result: Failed, err: errors.New("boom"),
			want: fakeAck{nacked: true, requeue: true}, dispatched: true},
		{name: "second failure is dead-lettered", redelivered: true, result: Failed, err: errors.New("boom"),
			want: fakeAck{nacked: true, requeue: false}, dispatched: true},
		{name: "invalid body is dead-lettered at once", body: []byte(`{"id":"nope"}`),
			want: fakeAck{rejected: true, requeue: false}},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			body := tc.body
			if body == nil {
				body = exampleBody(t)
			}
			ack := &fakeAck{}
			d := &fakeDispatcher{result: tc.result, err: tc.err}
			c := NewConsumer(nil, "matching-network", d, quiet)
			c.Handle(context.Background(), amqp.Delivery{Acknowledger: ack, Body: body, Redelivered: tc.redelivered,
				RoutingKey: "identity.profile-updated.v1"})
			if *ack != tc.want {
				t.Fatalf("settled %+v, want %+v", *ack, tc.want)
			}
			if (d.calls == 1) != tc.dispatched {
				t.Fatalf("dispatch calls = %d", d.calls)
			}
		})
	}
}

func TestHandleRequeuesOnShutdown(t *testing.T) {
	ctx, cancel := context.WithCancel(context.Background())
	cancel()
	ack := &fakeAck{}
	c := NewConsumer(nil, "q", &fakeDispatcher{result: Failed, err: context.Canceled}, slog.New(slog.NewJSONHandler(io.Discard, nil)))
	c.Handle(ctx, amqp.Delivery{Acknowledger: ack, Body: exampleBody(t), Redelivered: true})
	if !ack.nacked || !ack.requeue {
		t.Fatalf("want requeue on shutdown even when redelivered, got %+v", *ack)
	}
}

func TestInboxDispatcherRegistration(t *testing.T) {
	d := NewInboxDispatcher(nil).
		On("identity.profile-updated.v1", nil).
		On("identity.user-registered.v1", nil)
	got := d.EventTypes()
	if len(got) != 2 || got[0] != "identity.profile-updated.v1" || got[1] != "identity.user-registered.v1" {
		t.Fatalf("EventTypes = %v", got)
	}
	res, err := d.Dispatch(context.Background(), Envelope{Type: "product.created.v1"})
	if res != Ignored || err != nil {
		t.Fatalf("unregistered type: %v %v", res, err)
	}
	mustPanic(t, func() { d.On("identity.profile-updated.v1", nil) })
	mustPanic(t, func() { d.On("Not A Type", nil) })
}

func mustPanic(t *testing.T, f func()) {
	t.Helper()
	defer func() {
		if recover() == nil {
			t.Fatal("expected a panic")
		}
	}()
	f()
}
