package api

import (
	"context"
	"encoding/json"
	"errors"
	"io"
	"log/slog"
	"net/http"
	"net/http/httptest"
	"strings"
	"testing"
	"time"

	"github.com/golang-jwt/jwt/v5"
	"github.com/google/uuid"

	"github.com/hrithikmudgil/founderos/services/matching-network/internal/config"
	"github.com/hrithikmudgil/founderos/services/matching-network/internal/matching"
)

var testJWT = config.JWT{Issuer: "founderos", Audience: "founderos-web",
	SigningKey: []byte("dev-only-change-me-0123456789abcdef0123456789abcdef")}

type fakeProfiles struct {
	byID map[uuid.UUID]matching.Profile
	err  error
}

func (f *fakeProfiles) GetProfile(_ context.Context, id uuid.UUID) (matching.Profile, bool, error) {
	p, ok := f.byID[id]
	return p, ok, f.err
}

func (f *fakeProfiles) ListByRole(_ context.Context, role string) ([]matching.Profile, error) {
	var out []matching.Profile
	for _, p := range f.byID {
		if p.Role == role {
			out = append(out, p)
		}
	}
	return out, f.err
}

func ptr[T any](v T) *T { return &v }

type tokenOpts struct {
	sub, role, tid, iss, aud string
	exp                      time.Time
	method                   jwt.SigningMethod
	key                      []byte
}

func token(t *testing.T, o tokenOpts) string {
	t.Helper()
	if o.iss == "" {
		o.iss = testJWT.Issuer
	}
	if o.aud == "" {
		o.aud = testJWT.Audience
	}
	if o.tid == "" {
		o.tid = uuid.NewString()
	}
	if o.exp.IsZero() {
		o.exp = time.Now().Add(15 * time.Minute)
	}
	if o.method == nil {
		o.method = jwt.SigningMethodHS256
	}
	if o.key == nil {
		o.key = testJWT.SigningKey
	}
	c := jwt.MapClaims{"sub": o.sub, "role": o.role, "tid": o.tid, "iss": o.iss, "aud": o.aud, "exp": o.exp.Unix()}
	s, err := jwt.NewWithClaims(o.method, c).SignedString(o.key)
	if err != nil {
		t.Fatal(err)
	}
	return s
}

type fixture struct {
	handler  http.Handler
	profiles *fakeProfiles
	founder  matching.Profile
	strong   matching.Profile
	weak     matching.Profile
}

func newFixture(ready ...Check) *fixture {
	founder := matching.Profile{UserID: uuid.New(), Role: matching.RoleFounder, DisplayName: "Asha",
		Sector: ptr("AgriTech"), Stage: ptr("mvp"), City: ptr("Rohtak"), Sectors: []string{}, Stages: []string{}, Geographies: []string{}}
	strong := matching.Profile{UserID: uuid.New(), Role: matching.RoleInvestor, DisplayName: "Green Fund",
		Sectors: []string{"agritech"}, Stages: []string{"mvp"}, Geographies: []string{"Rohtak"},
		TicketMin: ptr[int64](500000), TicketMax: ptr[int64](5000000), Completeness: 90}
	weak := matching.Profile{UserID: uuid.New(), Role: matching.RoleInvestor, DisplayName: "City Angels",
		Sectors: []string{"fintech"}, Stages: []string{"seed"}, Geographies: []string{"Rohtak"}, Completeness: 70}
	mentor := matching.Profile{UserID: uuid.New(), Role: matching.RoleMentor, DisplayName: "M"}
	profiles := &fakeProfiles{byID: map[uuid.UUID]matching.Profile{
		founder.UserID: founder, strong.UserID: strong, weak.UserID: weak, mentor.UserID: mentor}}
	h := NewRouter(Deps{
		Log:      slog.New(slog.NewJSONHandler(io.Discard, nil)),
		Auth:     NewAuthenticator(testJWT),
		Profiles: profiles,
		Ready:    ready,
		Weights:  matching.DefaultInvestorWeights,
	})
	return &fixture{handler: h, profiles: profiles, founder: founder, strong: strong, weak: weak}
}

func (f *fixture) do(t *testing.T, method, path, bearer string, header ...string) *httptest.ResponseRecorder {
	t.Helper()
	req := httptest.NewRequest(method, path, nil)
	if bearer != "" {
		req.Header.Set("Authorization", "Bearer "+bearer)
	}
	for i := 0; i+1 < len(header); i += 2 {
		req.Header.Set(header[i], header[i+1])
	}
	rec := httptest.NewRecorder()
	f.handler.ServeHTTP(rec, req)
	return rec
}

func decodeProblem(t *testing.T, rec *httptest.ResponseRecorder) Problem {
	t.Helper()
	if ct := rec.Header().Get("Content-Type"); ct != "application/problem+json" {
		t.Fatalf("Content-Type %q, body %s", ct, rec.Body)
	}
	var p Problem
	if err := json.Unmarshal(rec.Body.Bytes(), &p); err != nil {
		t.Fatal(err)
	}
	if p.Status != rec.Code || p.Title == "" || p.Type == "" || p.CorrelationID == "" {
		t.Fatalf("incomplete problem %+v", p)
	}
	return p
}

func TestInvestorsRankedForFounder(t *testing.T) {
	f := newFixture()
	tok := token(t, tokenOpts{sub: f.founder.UserID.String(), role: "Founder"})
	rec := f.do(t, http.MethodGet, "/api/matching/investors", tok)
	if rec.Code != http.StatusOK {
		t.Fatalf("status %d: %s", rec.Code, rec.Body)
	}
	var body InvestorMatchesDTO
	if err := json.Unmarshal(rec.Body.Bytes(), &body); err != nil {
		t.Fatal(err)
	}
	if body.Total != 2 || len(body.Items) != 2 || body.Limit != 20 || body.Offset != 0 {
		t.Fatalf("paging %+v", body)
	}
	first, second := body.Items[0], body.Items[1]
	if first.UserID != f.strong.UserID || first.Score != 100 || first.Factors != (matching.InvestorFactors{Sector: 1, Stage: 1, Geography: 1}) {
		t.Fatalf("first %+v", first)
	}
	if second.UserID != f.weak.UserID || second.Score != 20 || second.Factors.Geography != 1 {
		t.Fatalf("second %+v", second)
	}
	if *first.TicketMin != 500000 || body.Weights != matching.DefaultInvestorWeights {
		t.Fatalf("fields %+v", body)
	}
	if !strings.Contains(rec.Body.String(), `"factors":{"sector":1,"stage":1,"geography":1}`) {
		t.Fatalf("JSON shape changed: %s", rec.Body)
	}
}

func TestInvestorsPaging(t *testing.T) {
	f := newFixture()
	tok := token(t, tokenOpts{sub: f.founder.UserID.String(), role: "Founder"})
	var body InvestorMatchesDTO
	rec := f.do(t, http.MethodGet, "/api/matching/investors?limit=1&offset=1", tok)
	_ = json.Unmarshal(rec.Body.Bytes(), &body)
	if rec.Code != 200 || len(body.Items) != 1 || body.Items[0].UserID != f.weak.UserID || body.Total != 2 {
		t.Fatalf("page 2: %d %s", rec.Code, rec.Body)
	}
	rec = f.do(t, http.MethodGet, "/api/matching/investors?offset=9223372036854775807", tok)
	_ = json.Unmarshal(rec.Body.Bytes(), &body)
	if rec.Code != 200 || len(body.Items) != 0 {
		t.Fatalf("huge offset: %d %s", rec.Code, rec.Body)
	}
	rec = f.do(t, http.MethodGet, "/api/matching/investors?limit=0&offset=-1", tok)
	if rec.Code != http.StatusBadRequest {
		t.Fatalf("status %d", rec.Code)
	}
	p := decodeProblem(t, rec)
	if len(p.Errors["limit"]) != 1 || len(p.Errors["offset"]) != 1 {
		t.Fatalf("errors %+v", p.Errors)
	}
}

func TestInvestorsRoleAndProfileRules(t *testing.T) {
	f := newFixture()
	rec := f.do(t, http.MethodGet, "/api/matching/investors", token(t, tokenOpts{sub: f.strong.UserID.String(), role: "Investor"}))
	if rec.Code != http.StatusForbidden {
		t.Fatalf("investor caller: %d", rec.Code)
	}
	decodeProblem(t, rec)

	rec = f.do(t, http.MethodGet, "/api/matching/investors", token(t, tokenOpts{sub: uuid.NewString(), role: "Founder"}))
	if rec.Code != http.StatusConflict {
		t.Fatalf("founder without projected profile: %d", rec.Code)
	}
	if p := decodeProblem(t, rec); !strings.Contains(p.Detail, "profile") {
		t.Fatalf("detail %q", p.Detail)
	}

	f.profiles.err = errors.New("db down")
	rec = f.do(t, http.MethodGet, "/api/matching/investors", token(t, tokenOpts{sub: f.founder.UserID.String(), role: "Founder"}))
	if rec.Code != http.StatusInternalServerError || strings.Contains(rec.Body.String(), "db down") {
		t.Fatalf("store error must be a 500 without details: %d %s", rec.Code, rec.Body)
	}
}

func TestAuthenticationFailsClosed(t *testing.T) {
	f := newFixture()
	sub := f.founder.UserID.String()
	cases := map[string]string{
		"no token":       "",
		"garbage":        "not-a-jwt",
		"wrong key":      token(t, tokenOpts{sub: sub, role: "Founder", key: []byte("another-key-0123456789abcdef0123456789abcdef")}),
		"wrong issuer":   token(t, tokenOpts{sub: sub, role: "Founder", iss: "evil"}),
		"wrong audience": token(t, tokenOpts{sub: sub, role: "Founder", aud: "other"}),
		"expired":        token(t, tokenOpts{sub: sub, role: "Founder", exp: time.Now().Add(-time.Minute)}),
		"HS512":          token(t, tokenOpts{sub: sub, role: "Founder", method: jwt.SigningMethodHS512}),
		"sub not uuid":   token(t, tokenOpts{sub: "alice", role: "Founder"}),
		"no role":        token(t, tokenOpts{sub: sub}),
	}
	for name, tok := range cases {
		t.Run(name, func(t *testing.T) {
			rec := f.do(t, http.MethodGet, "/api/matching/investors", tok)
			if rec.Code != http.StatusUnauthorized || rec.Header().Get("WWW-Authenticate") == "" {
				t.Fatalf("status %d, WWW-Authenticate %q", rec.Code, rec.Header().Get("WWW-Authenticate"))
			}
			decodeProblem(t, rec)
		})
	}
	// Within the 30 s clock skew a just-expired token is still accepted, as in .NET.
	rec := f.do(t, http.MethodGet, "/api/matching/investors",
		token(t, tokenOpts{sub: sub, role: "Founder", exp: time.Now().Add(-10 * time.Second)}))
	if rec.Code != http.StatusOK {
		t.Fatalf("token inside skew: %d", rec.Code)
	}
}

func TestCorrelationID(t *testing.T) {
	f := newFixture()
	rec := f.do(t, http.MethodGet, "/api/matching/nope", "", "X-Correlation-Id", "abc-123")
	if rec.Header().Get(CorrelationHeader) != "abc-123" {
		t.Fatalf("valid id not echoed: %q", rec.Header().Get(CorrelationHeader))
	}
	rec = f.do(t, http.MethodGet, "/healthz", "", "X-Correlation-Id", "bad id with spaces")
	if _, err := uuid.Parse(rec.Header().Get(CorrelationHeader)); err != nil {
		t.Fatalf("invalid id must be replaced by a UUID, got %q", rec.Header().Get(CorrelationHeader))
	}
	rec = f.do(t, http.MethodGet, "/api/matching/investors", "", "X-Correlation-Id", "trace-me")
	if p := decodeProblem(t, rec); p.CorrelationID != "trace-me" || p.Instance != "/api/matching/investors" {
		t.Fatalf("problem %+v", p)
	}
}

func TestHealthReadyMetricsAreAnonymous(t *testing.T) {
	f := newFixture(
		Check{Name: "database", Run: func(context.Context) error { return nil }},
		Check{Name: "rabbitmq", Run: func(context.Context) error { return errors.New("closed") }},
	)
	if rec := f.do(t, http.MethodGet, "/healthz", ""); rec.Code != 200 || !strings.Contains(rec.Body.String(), `"Healthy"`) {
		t.Fatalf("healthz %d %s", rec.Code, rec.Body)
	}
	rec := f.do(t, http.MethodGet, "/readyz", "")
	if rec.Code != http.StatusServiceUnavailable {
		t.Fatalf("readyz %d", rec.Code)
	}
	var report healthReport
	_ = json.Unmarshal(rec.Body.Bytes(), &report)
	if report.Status != "Unhealthy" || len(report.Checks) != 2 || report.Checks[0].Status != "Healthy" ||
		report.Checks[1].Name != "rabbitmq" || report.Checks[1].Status != "Unhealthy" || strings.Contains(rec.Body.String(), "closed") {
		t.Fatalf("report %s", rec.Body)
	}

	tok := token(t, tokenOpts{sub: f.founder.UserID.String(), role: "Founder"})
	f.do(t, http.MethodGet, "/api/matching/investors", tok)
	rec = f.do(t, http.MethodGet, "/metrics", "")
	body := rec.Body.String()
	if rec.Code != 200 || !strings.Contains(body, `http_request_duration_seconds_count{code="200",endpoint="/api/matching/investors",method="GET"}`) {
		t.Fatalf("metrics missing the request histogram:\n%s", body)
	}
}

func TestUnknownRoutesAreProblems(t *testing.T) {
	f := newFixture()
	if rec := f.do(t, http.MethodGet, "/api/unknown", ""); rec.Code != 404 {
		t.Fatalf("404 expected, got %d", rec.Code)
	} else {
		decodeProblem(t, rec)
	}
	if rec := f.do(t, http.MethodPost, "/healthz", ""); rec.Code != 405 {
		t.Fatalf("405 expected, got %d", rec.Code)
	} else {
		decodeProblem(t, rec)
	}
}
