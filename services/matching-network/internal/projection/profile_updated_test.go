package projection

import (
	"os"
	"path/filepath"
	"strings"
	"testing"
	"time"

	"github.com/hrithikmudgil/founderos/services/matching-network/internal/events"
	"github.com/hrithikmudgil/founderos/services/matching-network/internal/matching"
)

func TestContractExampleProjects(t *testing.T) {
	body, err := os.ReadFile(filepath.Join("..", "..", "..", "..", "contracts", "events", "examples", ProfileUpdatedType+".json"))
	if err != nil {
		t.Fatal(err)
	}
	e, err := events.Parse(body)
	if err != nil {
		t.Fatal(err)
	}
	var d ProfileUpdated
	if err := e.DecodeData(&d); err != nil {
		t.Fatal(err)
	}
	p, err := d.ToProfile(e.TenantID)
	if err != nil {
		t.Fatal(err)
	}
	if p.UserID.String() != "9b2f6c1d-3e4a-4b5c-8d6e-7f8091a2b3c4" || p.Role != matching.RoleFounder ||
		*p.Sector != "AgriTech" || *p.Stage != "mvp" || *p.City != "Rohtak" || *p.TeamSize != 4 ||
		len(p.Offers) != 2 || len(p.Asks) != 2 || p.Completeness != 100 || p.UpdatedAt.IsZero() {
		t.Fatalf("unexpected profile %+v", p)
	}
	if p.TenantID == nil || *p.TenantID != "5d8e4f2a-1b3c-4d5e-9f60-718293a4b5c6" {
		t.Fatalf("tenant not copied: %v", p.TenantID)
	}
	if p.Sectors == nil || p.Stages == nil || p.Geographies == nil || p.TicketMin != nil {
		t.Fatalf("investor fields should be empty, not nil: %+v", p)
	}
}

func TestInvestorDataWithOmittedNulls(t *testing.T) {
	raw := `{"userId":"0b8e8a52-6a0e-4f53-9f34-2d7a9d2f7e11","role":"Investor","displayName":"Ravi",
		"offers":[],"asks":[],"sectors":["AgriTech"],"stages":["mvp","seed"],"ticketMin":500000,
		"ticketMax":5000000,"geographies":["Rohtak","Delhi"],"completeness":80,
		"updatedAt":"2026-11-29T10:00:00+00:00","futureField":"ignored"}`
	e := events.Envelope{Data: []byte(raw)}
	var d ProfileUpdated
	if err := e.DecodeData(&d); err != nil {
		t.Fatal(err)
	}
	p, err := d.ToProfile(nil)
	if err != nil {
		t.Fatal(err)
	}
	if p.City != nil || p.Sector != nil || *p.TicketMin != 500000 || *p.TicketMax != 5000000 || len(p.Geographies) != 2 {
		t.Fatalf("unexpected %+v", p)
	}
}

func TestToProfileRejectsBadData(t *testing.T) {
	ok := ProfileUpdated{UserID: "0b8e8a52-6a0e-4f53-9f34-2d7a9d2f7e11", Role: "Founder", DisplayName: "A",
		UpdatedAt: events.Timestamp{Time: time.Date(2026, 11, 29, 10, 0, 0, 0, time.UTC)}}
	if _, err := ok.ToProfile(nil); err != nil {
		t.Fatalf("valid data rejected: %v", err)
	}
	cases := map[string]func(*ProfileUpdated){
		"userId":      func(d *ProfileUpdated) { d.UserID = "x" },
		"role":        func(d *ProfileUpdated) { d.Role = "Admin" },
		"displayName": func(d *ProfileUpdated) { d.DisplayName = " " },
		"updatedAt":   func(d *ProfileUpdated) { d.UpdatedAt = events.Timestamp{} },
	}
	for field, mutate := range cases {
		d := ok
		mutate(&d)
		if _, err := d.ToProfile(nil); err == nil || !strings.Contains(err.Error(), field) {
			t.Errorf("%s: want an error naming the field, got %v", field, err)
		}
	}
}

// TestDotNetProducedBodyProjects uses a body captured from the .NET identity-profile outbox (synthetic
// demo data). System.Text.Json writes "+" as + inside strings, so data.updatedAt arrives as
// "2026-11-29T10:26:34.564817\u002B00:00". Before Go 1.27, time.Time cannot decode that; events.Timestamp can on every version.
func TestDotNetProducedBodyProjects(t *testing.T) {
	body, err := os.ReadFile(filepath.Join("testdata", "dotnet-profile-updated.v1.json"))
	if err != nil {
		t.Fatal(err)
	}
	if !strings.Contains(string(body), `\u002B00:00`) {
		t.Fatal("fixture lost the escaped '+' it is meant to cover")
	}
	e, err := events.Parse(body)
	if err != nil {
		t.Fatal(err)
	}
	var d ProfileUpdated
	if err := e.DecodeData(&d); err != nil {
		t.Fatalf("decode .NET data: %v", err)
	}
	p, err := d.ToProfile(e.TenantID)
	if err != nil {
		t.Fatal(err)
	}
	want := time.Date(2026, 11, 29, 10, 26, 34, 564817000, time.UTC)
	if !p.UpdatedAt.Equal(want) || *p.Sector != "AgriTech" || p.Role != matching.RoleFounder {
		t.Fatalf("got %v %+v", p.UpdatedAt, p)
	}
}
