// Package projection turns consumed events into rows of the discovery projection.
package projection

import (
	"context"
	"fmt"
	"strings"
	"time"

	"github.com/google/uuid"
	"github.com/jackc/pgx/v5"

	"github.com/hrithikmudgil/founderos/services/matching-network/internal/events"
	"github.com/hrithikmudgil/founderos/services/matching-network/internal/matching"
	"github.com/hrithikmudgil/founderos/services/matching-network/internal/store"
)

// ProfileUpdatedType is the event this package projects.
const ProfileUpdatedType = "identity.profile-updated.v1"

// ProfileUpdated is the data of identity.profile-updated.v1
// (contracts/events/schemas/identity.profile-updated.v1.schema.json). Absent means null.
type ProfileUpdated struct {
	UserID       string           `json:"userId"`
	Role         string           `json:"role"`
	DisplayName  string           `json:"displayName"`
	City         *string          `json:"city,omitempty"`
	Bio          *string          `json:"bio,omitempty"`
	StartupName  *string          `json:"startupName,omitempty"`
	Sector       *string          `json:"sector,omitempty"`
	Stage        *string          `json:"stage,omitempty"`
	TeamSize     *int             `json:"teamSize,omitempty"`
	Offers       []string         `json:"offers"`
	Asks         []string         `json:"asks"`
	Sectors      []string         `json:"sectors"`
	Stages       []string         `json:"stages"`
	TicketMin    *int64           `json:"ticketMin,omitempty"`
	TicketMax    *int64           `json:"ticketMax,omitempty"`
	Geographies  []string         `json:"geographies"`
	Completeness int              `json:"completeness"`
	UpdatedAt    events.Timestamp `json:"updatedAt"`
}

// ToProfile validates the fields the projection depends on and converts the event to a Profile.
func (d ProfileUpdated) ToProfile(tenantID *string) (matching.Profile, error) {
	id, err := uuid.Parse(d.UserID)
	if err != nil || id == uuid.Nil {
		return matching.Profile{}, fmt.Errorf("userId %q is not a UUID", d.UserID)
	}
	switch d.Role {
	case matching.RoleFounder, matching.RoleInvestor, matching.RoleMentor:
	default:
		return matching.Profile{}, fmt.Errorf("role %q is not Founder, Investor or Mentor", d.Role)
	}
	if strings.TrimSpace(d.DisplayName) == "" {
		return matching.Profile{}, fmt.Errorf("displayName is empty")
	}
	if d.UpdatedAt.IsZero() {
		return matching.Profile{}, fmt.Errorf("updatedAt is missing")
	}
	return matching.Profile{
		UserID:       id,
		TenantID:     tenantID,
		Role:         d.Role,
		DisplayName:  d.DisplayName,
		City:         d.City,
		Bio:          d.Bio,
		StartupName:  d.StartupName,
		Sector:       d.Sector,
		Stage:        d.Stage,
		TeamSize:     d.TeamSize,
		Offers:       orEmpty(d.Offers),
		Asks:         orEmpty(d.Asks),
		Sectors:      orEmpty(d.Sectors),
		Stages:       orEmpty(d.Stages),
		TicketMin:    d.TicketMin,
		TicketMax:    d.TicketMax,
		Geographies:  orEmpty(d.Geographies),
		Completeness: d.Completeness,
		UpdatedAt:    d.UpdatedAt.UTC(),
	}, nil
}

// HandleProfileUpdated is the events.Handler for identity.profile-updated.v1: it upserts the profile
// in the same transaction that records the event id.
func HandleProfileUpdated(now func() time.Time) events.Handler {
	return func(ctx context.Context, tx pgx.Tx, e events.Envelope) error {
		var data ProfileUpdated
		if err := e.DecodeData(&data); err != nil {
			return err
		}
		p, err := data.ToProfile(e.TenantID)
		if err != nil {
			return fmt.Errorf("event %s: %w", e.ID, err)
		}
		_, err = store.UpsertProfile(ctx, tx, p, e.ID, now())
		return err
	}
}

func orEmpty(s []string) []string {
	if s == nil {
		return []string{}
	}
	return s
}
