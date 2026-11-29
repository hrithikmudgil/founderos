package events

import (
	"context"
	"errors"
	"fmt"
	"log/slog"
	"sync"
	"time"

	amqp "github.com/rabbitmq/amqp091-go"

	"github.com/hrithikmudgil/founderos/services/matching-network/internal/observability"
)

// Connection is one lazily opened broker connection shared by the consumer and the publisher.
// After the broker closes it, the next Get dials again (amqp091-go has no automatic recovery).
type Connection struct {
	url  string
	mu   sync.Mutex
	conn *amqp.Connection
}

// NewConnection does not dial; the first Get does.
func NewConnection(url string) *Connection { return &Connection{url: url} }

// Get returns an open connection, dialling if needed.
func (c *Connection) Get() (*amqp.Connection, error) {
	c.mu.Lock()
	defer c.mu.Unlock()
	if c.conn != nil && !c.conn.IsClosed() {
		return c.conn, nil
	}
	conn, err := amqp.DialConfig(c.url, amqp.Config{
		Heartbeat:  10 * time.Second,
		Locale:     "en_US",
		Properties: amqp.Table{"connection_name": "matching-network"},
	})
	if err != nil {
		return nil, fmt.Errorf("dial broker: %w", err)
	}
	c.conn = conn
	return conn, nil
}

// IsOpen reports whether the connection is currently open (used by /readyz).
func (c *Connection) IsOpen() bool {
	c.mu.Lock()
	defer c.mu.Unlock()
	return c.conn != nil && !c.conn.IsClosed()
}

// Close closes the connection if it is open.
func (c *Connection) Close() error {
	c.mu.Lock()
	defer c.mu.Unlock()
	if c.conn == nil || c.conn.IsClosed() {
		return nil
	}
	return c.conn.Close()
}

// Consumer consumes one durable queue bound to the dispatcher's event types, with the same topology
// and failure rules as the .NET RabbitMqConsumerService:
//   - queue <name> (durable) with x-dead-letter-exchange founderos.events.dlx and
//     x-dead-letter-routing-key <name>; dead-letter queue <name>.dlq bound to that exchange;
//   - a body that is not a valid envelope is rejected without requeue (straight to the DLQ);
//   - a failing event is requeued once; if it fails again on redelivery it is dead-lettered;
//   - handled, duplicate and ignored events are acknowledged.
type Consumer struct {
	conn       *Connection
	queue      string
	dispatcher Dispatcher
	prefetch   int
	log        *slog.Logger
}

// NewConsumer creates a consumer for queue (by convention the service name).
func NewConsumer(conn *Connection, queue string, d Dispatcher, log *slog.Logger) *Consumer {
	return &Consumer{conn: conn, queue: queue, dispatcher: d, prefetch: 16, log: log}
}

// Run consumes until ctx is cancelled, reconnecting with exponential back-off (1 s to 30 s).
func (c *Consumer) Run(ctx context.Context) {
	backoff := time.Second
	for ctx.Err() == nil {
		started, err := c.consumeOnce(ctx)
		if ctx.Err() != nil {
			return
		}
		if started {
			backoff = time.Second // the queue had been consumed; start the back-off again from 1 s
		}
		c.log.Warn("consumer stopped; reconnecting", "queue", c.queue, "error", errString(err), "delay", backoff.String())
		select {
		case <-ctx.Done():
			return
		case <-time.After(backoff):
		}
		if backoff *= 2; backoff > 30*time.Second {
			backoff = 30 * time.Second
		}
	}
}

// consumeOnce returns when the channel closes or ctx is cancelled; started is true once deliveries flowed.
func (c *Consumer) consumeOnce(ctx context.Context) (started bool, err error) {
	conn, err := c.conn.Get()
	if err != nil {
		return false, err
	}
	ch, err := conn.Channel()
	if err != nil {
		return false, fmt.Errorf("open channel: %w", err)
	}
	defer ch.Close()

	if err := DeclareTopology(ch, c.queue, c.dispatcher.EventTypes()); err != nil {
		return false, err
	}
	if err := ch.Qos(c.prefetch, 0, false); err != nil {
		return false, fmt.Errorf("set prefetch: %w", err)
	}
	deliveries, err := ch.Consume(c.queue, "", false, false, false, false, nil)
	if err != nil {
		return false, fmt.Errorf("consume %s: %w", c.queue, err)
	}
	c.log.Info("consuming", "queue", c.queue, "eventTypes", c.dispatcher.EventTypes())

	closed := ch.NotifyClose(make(chan *amqp.Error, 1))
	for {
		select {
		case <-ctx.Done():
			return true, nil
		case amqpErr := <-closed:
			if amqpErr != nil {
				return true, amqpErr
			}
			return true, errors.New("channel closed")
		case d, ok := <-deliveries:
			if !ok {
				return true, errors.New("delivery channel closed")
			}
			c.Handle(ctx, d)
		}
	}
}

// DeclareTopology declares the exchanges, the queue with its dead-letter queue, and the bindings.
// Declarations are idempotent and use the same arguments as the .NET consumer.
func DeclareTopology(ch *amqp.Channel, queue string, eventTypes []string) error {
	if err := ch.ExchangeDeclare(Exchange, amqp.ExchangeTopic, true, false, false, false, nil); err != nil {
		return fmt.Errorf("declare %s: %w", Exchange, err)
	}
	if err := ch.ExchangeDeclare(DeadLetterExchange, amqp.ExchangeDirect, true, false, false, false, nil); err != nil {
		return fmt.Errorf("declare %s: %w", DeadLetterExchange, err)
	}
	dlq := queue + ".dlq"
	if _, err := ch.QueueDeclare(dlq, true, false, false, false, nil); err != nil {
		return fmt.Errorf("declare %s: %w", dlq, err)
	}
	if err := ch.QueueBind(dlq, queue, DeadLetterExchange, false, nil); err != nil {
		return fmt.Errorf("bind %s: %w", dlq, err)
	}
	args := amqp.Table{"x-dead-letter-exchange": DeadLetterExchange, "x-dead-letter-routing-key": queue}
	if _, err := ch.QueueDeclare(queue, true, false, false, false, args); err != nil {
		return fmt.Errorf("declare %s: %w", queue, err)
	}
	for _, t := range eventTypes {
		if err := ch.QueueBind(queue, t, Exchange, false, nil); err != nil {
			return fmt.Errorf("bind %s to %s: %w", queue, t, err)
		}
	}
	return nil
}

// Handle processes one delivery and acknowledges, requeues or dead-letters it. Exported for tests.
func (c *Consumer) Handle(ctx context.Context, d amqp.Delivery) {
	env, err := Parse(d.Body)
	if err != nil {
		observability.EventsConsumed.WithLabelValues(d.RoutingKey, string(Invalid)).Inc()
		c.log.Error("message is not a valid event envelope; dead-lettering it",
			"queue", c.queue, "messageId", d.MessageId, "error", err.Error())
		c.settle(d.Reject(false))
		return
	}

	log := c.log.With("correlationId", env.CorrelationID, "eventId", env.ID.String(), "eventType", env.Type)
	res, err := c.dispatcher.Dispatch(ctx, env)
	if err != nil {
		observability.EventsConsumed.WithLabelValues(env.Type, string(Failed)).Inc()
		if ctx.Err() != nil {
			// Shutting down: give the message back without counting it as a delivery failure.
			c.settle(d.Nack(false, true))
			return
		}
		// First failure: requeue once. Second failure: dead-letter, so one bad event cannot block the queue.
		requeue := !d.Redelivered
		action := "dead-lettering"
		if requeue {
			action = "requeueing once"
		}
		log.Error("handling event failed; "+action, "error", err.Error())
		c.settle(d.Nack(false, requeue))
		return
	}
	observability.EventsConsumed.WithLabelValues(env.Type, string(res)).Inc()
	log.Info("event consumed", "result", string(res))
	c.settle(d.Ack(false))
}

func (c *Consumer) settle(err error) {
	if err != nil {
		// The channel is gone; the broker redelivers the message on the next connection.
		c.log.Warn("could not settle delivery", "queue", c.queue, "error", err.Error())
	}
}

// Publisher publishes envelopes to founderos.events with the same message properties as the .NET
// publisher (message id, type, correlation id, JSON, persistent) and waits for the broker's confirm.
// B-04 puts it behind a transactional outbox; A-06 uses it only in the round-trip test.
type Publisher struct {
	conn *Connection
	mu   sync.Mutex
	ch   *amqp.Channel
}

// NewPublisher creates a publisher on conn.
func NewPublisher(conn *Connection) *Publisher { return &Publisher{conn: conn} }

// Publish sends e with routing key e.Type and returns once the broker confirms it.
func (p *Publisher) Publish(ctx context.Context, e Envelope) error {
	body, err := e.Marshal()
	if err != nil {
		return err
	}
	p.mu.Lock()
	defer p.mu.Unlock()
	ch, err := p.channel()
	if err != nil {
		return err
	}
	confirm, err := ch.PublishWithDeferredConfirmWithContext(ctx, Exchange, e.Type, false, false, amqp.Publishing{
		MessageId:       e.ID.String(),
		Type:            e.Type,
		CorrelationId:   e.CorrelationID,
		ContentType:     "application/json",
		ContentEncoding: "utf-8",
		DeliveryMode:    amqp.Persistent,
		Timestamp:       time.Now().UTC(),
		Body:            body,
	})
	if err != nil {
		p.reset()
		return fmt.Errorf("publish %s: %w", e.Type, err)
	}
	ok, err := confirm.WaitContext(ctx)
	if err != nil {
		p.reset()
		return fmt.Errorf("wait for confirm of %s: %w", e.ID, err)
	}
	if !ok {
		return fmt.Errorf("broker nacked event %s", e.ID)
	}
	observability.EventsPublished.WithLabelValues(e.Type).Inc()
	return nil
}

func (p *Publisher) channel() (*amqp.Channel, error) {
	if p.ch != nil && !p.ch.IsClosed() {
		return p.ch, nil
	}
	conn, err := p.conn.Get()
	if err != nil {
		return nil, err
	}
	ch, err := conn.Channel()
	if err != nil {
		return nil, fmt.Errorf("open channel: %w", err)
	}
	if err := ch.Confirm(false); err != nil {
		_ = ch.Close()
		return nil, fmt.Errorf("enable confirms: %w", err)
	}
	if err := ch.ExchangeDeclare(Exchange, amqp.ExchangeTopic, true, false, false, false, nil); err != nil {
		_ = ch.Close()
		return nil, fmt.Errorf("declare %s: %w", Exchange, err)
	}
	p.ch = ch
	return ch, nil
}

func (p *Publisher) reset() {
	if p.ch != nil {
		_ = p.ch.Close()
		p.ch = nil
	}
}

func errString(err error) string {
	if err == nil {
		return ""
	}
	return err.Error()
}
