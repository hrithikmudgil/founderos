// Package store is the PostgreSQL access of matching-network (database matching_db, role svc_matching):
// committed SQL migrations and the profile projection.
package store

import (
	"context"
	"embed"
	"errors"
	"fmt"
	"io/fs"
	"sort"
	"strings"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"
	"github.com/jackc/pgx/v5/pgxpool"

	"github.com/hrithikmudgil/founderos/services/matching-network/internal/matching"
)

//go:embed migrations/*.sql
var migrationFiles embed.FS

// migrationLockKey serialises migrations when several replicas start at once (pg_advisory_lock).
const migrationLockKey int64 = 0x6d61746368696e67 // "matching"

// Store wraps the connection pool.
type Store struct {
	Pool *pgxpool.Pool
}

// New wraps pool.
func New(pool *pgxpool.Pool) *Store { return &Store{Pool: pool} }

// Ping checks that the database answers (used by /readyz).
func (s *Store) Ping(ctx context.Context) error { return s.Pool.Ping(ctx) }

// Migrations returns the embedded migration names in apply order.
func Migrations() ([]string, error) {
	names, err := fs.Glob(migrationFiles, "migrations/*.sql")
	if err != nil {
		return nil, err
	}
	sort.Strings(names)
	return names, nil
}

// Migrate applies every embedded migration that is not in schema_migrations yet, each in its own
// transaction, under an advisory lock. It returns the versions it applied.
func Migrate(ctx context.Context, pool *pgxpool.Pool) ([]string, error) {
	conn, err := pool.Acquire(ctx)
	if err != nil {
		return nil, err
	}
	defer conn.Release()

	if _, err := conn.Exec(ctx, "SELECT pg_advisory_lock($1)", migrationLockKey); err != nil {
		return nil, fmt.Errorf("take migration lock: %w", err)
	}
	defer func() {
		_, _ = conn.Exec(context.WithoutCancel(ctx), "SELECT pg_advisory_unlock($1)", migrationLockKey)
	}()

	if _, err := conn.Exec(ctx, `CREATE TABLE IF NOT EXISTS schema_migrations (
		version    text        PRIMARY KEY,
		applied_at timestamptz NOT NULL DEFAULT now())`); err != nil {
		return nil, fmt.Errorf("create schema_migrations: %w", err)
	}

	names, err := Migrations()
	if err != nil {
		return nil, err
	}
	var applied []string
	for _, name := range names {
		version := strings.TrimSuffix(strings.TrimPrefix(name, "migrations/"), ".sql")
		var exists bool
		if err := conn.QueryRow(ctx, "SELECT EXISTS (SELECT 1 FROM schema_migrations WHERE version = $1)", version).Scan(&exists); err != nil {
			return applied, err
		}
		if exists {
			continue
		}
		sql, err := migrationFiles.ReadFile(name)
		if err != nil {
			return applied, err
		}
		err = pgx.BeginFunc(ctx, conn.Conn(), func(tx pgx.Tx) error {
			if _, err := tx.Exec(ctx, string(sql)); err != nil {
				return err
			}
			_, err := tx.Exec(ctx, "INSERT INTO schema_migrations (version) VALUES ($1)", version)
			return err
		})
		if err != nil {
			return applied, fmt.Errorf("migration %s: %w", version, err)
		}
		applied = append(applied, version)
	}
	return applied, nil
}

// UpsertProfile stores p inside tx. An older profile (by UpdatedAt) never overwrites a newer one,
// because delivery is at-least-once and not ordered across redeliveries. It reports whether the row
// was written.
func UpsertProfile(ctx context.Context, tx pgx.Tx, p matching.Profile, eventID uuid.UUID, now time.Time) (bool, error) {
	tag, err := tx.Exec(ctx, `
INSERT INTO profiles (user_id, tenant_id, role, display_name, city, bio, startup_name, sector, stage,
    team_size, offers, asks, sectors, stages, ticket_min, ticket_max, geographies, completeness,
    profile_updated_at, last_event_id, projected_at)
VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10, $11, $12, $13, $14, $15, $16, $17, $18, $19, $20, $21)
ON CONFLICT (user_id) DO UPDATE SET
    tenant_id = EXCLUDED.tenant_id, role = EXCLUDED.role, display_name = EXCLUDED.display_name,
    city = EXCLUDED.city, bio = EXCLUDED.bio, startup_name = EXCLUDED.startup_name,
    sector = EXCLUDED.sector, stage = EXCLUDED.stage, team_size = EXCLUDED.team_size,
    offers = EXCLUDED.offers, asks = EXCLUDED.asks, sectors = EXCLUDED.sectors, stages = EXCLUDED.stages,
    ticket_min = EXCLUDED.ticket_min, ticket_max = EXCLUDED.ticket_max, geographies = EXCLUDED.geographies,
    completeness = EXCLUDED.completeness, profile_updated_at = EXCLUDED.profile_updated_at,
    last_event_id = EXCLUDED.last_event_id, projected_at = EXCLUDED.projected_at
WHERE profiles.profile_updated_at <= EXCLUDED.profile_updated_at`,
		p.UserID, p.TenantID, p.Role, p.DisplayName, p.City, p.Bio, p.StartupName, p.Sector, p.Stage,
		p.TeamSize, nonNil(p.Offers), nonNil(p.Asks), nonNil(p.Sectors), nonNil(p.Stages), p.TicketMin, p.TicketMax,
		nonNil(p.Geographies), p.Completeness, p.UpdatedAt.UTC(), eventID, now.UTC())
	if err != nil {
		return false, fmt.Errorf("upsert profile %s: %w", p.UserID, err)
	}
	return tag.RowsAffected() == 1, nil
}

const profileColumns = `user_id, tenant_id, role, display_name, city, bio, startup_name, sector, stage,
    team_size, offers, asks, sectors, stages, ticket_min, ticket_max, geographies, completeness, profile_updated_at`

// GetProfile returns the projected profile of userID; ok is false if none has been received yet.
func (s *Store) GetProfile(ctx context.Context, userID uuid.UUID) (p matching.Profile, ok bool, err error) {
	row := s.Pool.QueryRow(ctx, "SELECT "+profileColumns+" FROM profiles WHERE user_id = $1", userID)
	p, err = scanProfile(row)
	if errors.Is(err, pgx.ErrNoRows) {
		return matching.Profile{}, false, nil
	}
	if err != nil {
		return matching.Profile{}, false, err
	}
	return p, true, nil
}

// ListByRole returns every projected profile with role. A-06 ranks in memory; the data set is a few
// thousand rows (product brief). B-03 moves discovery filters into SQL.
func (s *Store) ListByRole(ctx context.Context, role string) ([]matching.Profile, error) {
	rows, err := s.Pool.Query(ctx, "SELECT "+profileColumns+" FROM profiles WHERE role = $1", role)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	var out []matching.Profile
	for rows.Next() {
		p, err := scanProfile(rows)
		if err != nil {
			return nil, err
		}
		out = append(out, p)
	}
	return out, rows.Err()
}

func scanProfile(row pgx.Row) (matching.Profile, error) {
	var p matching.Profile
	err := row.Scan(&p.UserID, &p.TenantID, &p.Role, &p.DisplayName, &p.City, &p.Bio, &p.StartupName,
		&p.Sector, &p.Stage, &p.TeamSize, &p.Offers, &p.Asks, &p.Sectors, &p.Stages, &p.TicketMin,
		&p.TicketMax, &p.Geographies, &p.Completeness, &p.UpdatedAt)
	p.Offers, p.Asks, p.Sectors = nonNil(p.Offers), nonNil(p.Asks), nonNil(p.Sectors)
	p.Stages, p.Geographies = nonNil(p.Stages), nonNil(p.Geographies)
	return p, err
}

func nonNil(s []string) []string {
	if s == nil {
		return []string{}
	}
	return s
}
