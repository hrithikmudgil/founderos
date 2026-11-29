package api

import (
	"context"
	"errors"
	"net/http"
	"strings"
	"time"

	"github.com/golang-jwt/jwt/v5"
	"github.com/google/uuid"

	"github.com/hrithikmudgil/founderos/services/matching-network/internal/config"
)

// ClockSkew matches the .NET services (JwtSetup.ClockSkew).
const ClockSkew = 30 * time.Second

// Principal is the authenticated caller, from the claims sub, role and tid.
type Principal struct {
	UserID   uuid.UUID
	Role     string
	TenantID string
}

// PrincipalFrom returns the caller of an authenticated request.
func PrincipalFrom(ctx context.Context) (Principal, bool) {
	p, ok := ctx.Value(principalKey).(Principal)
	return p, ok
}

type claims struct {
	Role     string `json:"role"`
	TenantID string `json:"tid"`
	jwt.RegisteredClaims
}

// Authenticator validates access tokens with the same rules as the gateway and the .NET services:
// HS256 only; issuer, audience, expiry and signature checked; 30 s clock skew.
type Authenticator struct {
	cfg    config.JWT
	parser *jwt.Parser
}

// NewAuthenticator creates an authenticator for cfg.
func NewAuthenticator(cfg config.JWT) *Authenticator {
	return &Authenticator{cfg: cfg, parser: jwt.NewParser(
		jwt.WithValidMethods([]string{jwt.SigningMethodHS256.Alg()}),
		jwt.WithIssuer(cfg.Issuer),
		jwt.WithAudience(cfg.Audience),
		jwt.WithExpirationRequired(),
		jwt.WithLeeway(ClockSkew),
	)}
}

// Parse validates a raw token and returns the principal.
func (a *Authenticator) Parse(raw string) (Principal, error) {
	var c claims
	_, err := a.parser.ParseWithClaims(raw, &c, func(*jwt.Token) (any, error) { return a.cfg.SigningKey, nil })
	if err != nil {
		return Principal{}, err
	}
	id, err := uuid.Parse(c.Subject)
	if err != nil {
		return Principal{}, errors.New("sub is not a UUID")
	}
	if c.Role == "" || c.TenantID == "" {
		return Principal{}, errors.New("role or tid claim is missing")
	}
	return Principal{UserID: id, Role: c.Role, TenantID: c.TenantID}, nil
}

// Require rejects requests without a valid bearer token with 401 problem+json.
func (a *Authenticator) Require(next http.Handler) http.Handler {
	return http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		raw, ok := strings.CutPrefix(r.Header.Get("Authorization"), "Bearer ")
		if !ok || strings.TrimSpace(raw) == "" {
			w.Header().Set("WWW-Authenticate", "Bearer")
			writeProblem(w, r, http.StatusUnauthorized, "", "A bearer token is required.")
			return
		}
		p, err := a.Parse(strings.TrimSpace(raw))
		if err != nil {
			w.Header().Set("WWW-Authenticate", `Bearer error="invalid_token"`)
			writeProblem(w, r, http.StatusUnauthorized, "", "The bearer token is invalid or expired.")
			return
		}
		next.ServeHTTP(w, r.WithContext(context.WithValue(r.Context(), principalKey, p)))
	})
}
