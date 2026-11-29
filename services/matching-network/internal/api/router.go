// Package api is the HTTP interface of matching-network. The gateway forwards public paths unchanged,
// so routes are the full public paths (/api/matching/...).
package api

import (
	"context"
	"log/slog"
	"net/http"
	"strconv"
	"time"

	"github.com/go-chi/chi/v5"
	"github.com/google/uuid"
	"github.com/prometheus/client_golang/prometheus/promhttp"

	"github.com/hrithikmudgil/founderos/services/matching-network/internal/matching"
)

// Profiles reads the discovery projection.
type Profiles interface {
	GetProfile(ctx context.Context, userID uuid.UUID) (matching.Profile, bool, error)
	ListByRole(ctx context.Context, role string) ([]matching.Profile, error)
}

// Check is one readiness dependency (database, rabbitmq).
type Check struct {
	Name string
	Run  func(ctx context.Context) error
}

// CheckTimeout bounds one readiness check, like HealthTags.CheckTimeout in .NET.
const CheckTimeout = 3 * time.Second

// Deps are the router's collaborators.
type Deps struct {
	Log      *slog.Logger
	Auth     *Authenticator
	Profiles Profiles
	Ready    []Check
	Weights  matching.InvestorWeights
}

// NewRouter builds the HTTP handler.
func NewRouter(d Deps) http.Handler {
	r := chi.NewRouter()
	r.Use(correlation, observe(d.Log))

	r.NotFound(func(w http.ResponseWriter, r *http.Request) {
		writeProblem(w, r, http.StatusNotFound, "", "")
	})
	r.MethodNotAllowed(func(w http.ResponseWriter, r *http.Request) {
		writeProblem(w, r, http.StatusMethodNotAllowed, "", "")
	})

	r.Get("/healthz", func(w http.ResponseWriter, _ *http.Request) {
		writeJSON(w, http.StatusOK, healthReport{Status: "Healthy", Checks: []checkResult{}})
	})
	r.Get("/readyz", ready(d.Ready))
	r.Method(http.MethodGet, "/metrics", promhttp.Handler())

	r.Group(func(r chi.Router) {
		r.Use(d.Auth.Require)
		r.Get("/api/matching/investors", investors(d))
	})
	return r
}

type healthReport struct {
	Status string        `json:"status"`
	Checks []checkResult `json:"checks"`
}

type checkResult struct {
	Name        string `json:"name"`
	Status      string `json:"status"`
	Description string `json:"description,omitempty"`
}

// ready runs every check with a time limit; 200 when all pass, otherwise 503. Same JSON shape as
// the .NET /readyz, without exception details.
func ready(checks []Check) http.HandlerFunc {
	return func(w http.ResponseWriter, r *http.Request) {
		report := healthReport{Status: "Healthy", Checks: make([]checkResult, 0, len(checks))}
		for _, c := range checks {
			ctx, cancel := context.WithTimeout(r.Context(), CheckTimeout)
			err := c.Run(ctx)
			cancel()
			res := checkResult{Name: c.Name, Status: "Healthy"}
			if err != nil {
				res.Status, res.Description = "Unhealthy", c.Name+" is unreachable."
				report.Status = "Unhealthy"
			}
			report.Checks = append(report.Checks, res)
		}
		status := http.StatusOK
		if report.Status != "Healthy" {
			status = http.StatusServiceUnavailable
		}
		writeJSON(w, status, report)
	}
}

// InvestorMatchDTO is one item of GET /api/matching/investors.
type InvestorMatchDTO struct {
	UserID       uuid.UUID                `json:"userId"`
	DisplayName  string                   `json:"displayName"`
	City         *string                  `json:"city,omitempty"`
	Bio          *string                  `json:"bio,omitempty"`
	Sectors      []string                 `json:"sectors"`
	Stages       []string                 `json:"stages"`
	TicketMin    *int64                   `json:"ticketMin,omitempty"`
	TicketMax    *int64                   `json:"ticketMax,omitempty"`
	Geographies  []string                 `json:"geographies"`
	Completeness int                      `json:"completeness"`
	Score        float64                  `json:"score"`
	Factors      matching.InvestorFactors `json:"factors"`
}

// InvestorMatchesDTO is the body of GET /api/matching/investors.
type InvestorMatchesDTO struct {
	Items   []InvestorMatchDTO       `json:"items"`
	Total   int                      `json:"total"`
	Limit   int                      `json:"limit"`
	Offset  int                      `json:"offset"`
	Weights matching.InvestorWeights `json:"weights"`
}

// investors ranks every projected investor for the calling founder, using the founder's own
// projected profile (sector, stage, city).
func investors(d Deps) http.HandlerFunc {
	return func(w http.ResponseWriter, r *http.Request) {
		limit, offset, errs := paging(r)
		if len(errs) > 0 {
			writeValidation(w, r, errs)
			return
		}
		caller, _ := PrincipalFrom(r.Context())
		if caller.Role != matching.RoleFounder {
			writeProblem(w, r, http.StatusForbidden, "", "Only founders can be matched with investors.")
			return
		}
		founder, ok, err := d.Profiles.GetProfile(r.Context(), caller.UserID)
		if err != nil {
			d.Log.Error("read founder profile", "correlationId", CorrelationIDFrom(r.Context()), "error", err.Error())
			writeProblem(w, r, http.StatusInternalServerError, "An error occurred while processing your request.", "")
			return
		}
		if !ok || founder.Role != matching.RoleFounder {
			writeProblem(w, r, http.StatusConflict, "Founder profile not available",
				"No founder profile has reached matching yet. Save your profile, then try again in a few seconds.")
			return
		}
		candidates, err := d.Profiles.ListByRole(r.Context(), matching.RoleInvestor)
		if err != nil {
			d.Log.Error("list investors", "correlationId", CorrelationIDFrom(r.Context()), "error", err.Error())
			writeProblem(w, r, http.StatusInternalServerError, "An error occurred while processing your request.", "")
			return
		}

		ranked := matching.RankInvestors(founder, candidates, d.Weights)
		body := InvestorMatchesDTO{Items: []InvestorMatchDTO{}, Total: len(ranked), Limit: limit, Offset: offset, Weights: d.Weights}
		for i := offset; i < len(ranked) && i-offset < limit; i++ {
			m := ranked[i]
			body.Items = append(body.Items, InvestorMatchDTO{
				UserID: m.Investor.UserID, DisplayName: m.Investor.DisplayName, City: m.Investor.City, Bio: m.Investor.Bio,
				Sectors: m.Investor.Sectors, Stages: m.Investor.Stages, TicketMin: m.Investor.TicketMin,
				TicketMax: m.Investor.TicketMax, Geographies: m.Investor.Geographies,
				Completeness: m.Investor.Completeness, Score: m.Score, Factors: m.Factors,
			})
		}
		writeJSON(w, http.StatusOK, body)
	}
}

// paging reads limit (1 to 100, default 20) and offset (0 or more, default 0), like the product API.
func paging(r *http.Request) (limit, offset int, errs map[string][]string) {
	limit, offset = 20, 0
	errs = map[string][]string{}
	q := r.URL.Query()
	if raw := q.Get("limit"); raw != "" {
		v, err := strconv.Atoi(raw)
		if err != nil || v < 1 || v > 100 {
			errs["limit"] = []string{"limit must be a whole number from 1 to 100."}
		} else {
			limit = v
		}
	}
	if raw := q.Get("offset"); raw != "" {
		v, err := strconv.Atoi(raw)
		if err != nil || v < 0 {
			errs["offset"] = []string{"offset must be a whole number, 0 or more."}
		} else {
			offset = v
		}
	}
	return limit, offset, errs
}
