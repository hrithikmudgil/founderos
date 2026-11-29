// Package matching holds the domain of matching-network: the projected public profiles and the
// transparent, weighted scoring rules (services/matching-network/README.md). No I/O here.
package matching

import (
	"strings"
	"time"

	"github.com/google/uuid"
)

// Roles as they appear in the JWT `role` claim and in identity.profile-updated.v1.
const (
	RoleFounder  = "Founder"
	RoleInvestor = "Investor"
	RoleMentor   = "Mentor"
)

// Profile is one row of the discovery projection built from identity.profile-updated.v1. It is an
// intentionally cross-tenant, read-only copy of public profile data (ADR-0001); it has no e-mail.
// Optional values are nil; lists are never nil.
type Profile struct {
	UserID      uuid.UUID
	TenantID    *string
	Role        string
	DisplayName string
	City        *string
	Bio         *string
	// Founder fields.
	StartupName *string
	Sector      *string
	Stage       *string
	TeamSize    *int
	Offers      []string
	Asks        []string
	// Investor fields.
	Sectors     []string
	Stages      []string
	TicketMin   *int64
	TicketMax   *int64
	Geographies []string

	Completeness int
	UpdatedAt    time.Time
}

// norm is the comparison form of free text: trimmed and case-folded (STATUS.md: compare text
// values case-insensitively).
func norm(s string) string { return strings.ToLower(strings.TrimSpace(s)) }

// containsFold reports whether list contains v (both normalised). An empty v never matches.
func containsFold(list []string, v *string) bool {
	if v == nil {
		return false
	}
	want := norm(*v)
	if want == "" {
		return false
	}
	for _, item := range list {
		if norm(item) == want {
			return true
		}
	}
	return false
}
