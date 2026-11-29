package events

import (
	"encoding/json"
	"errors"
	"os"
	"path/filepath"
	"regexp"
	"sort"
	"strings"
	"testing"
	"time"

	"github.com/google/uuid"
)

// contractsDir is the repository's contracts/events folder, relative to this package.
var contractsDir = filepath.Join("..", "..", "..", "..", "contracts", "events")

type envelopeSchema struct {
	Required   []string                   `json:"required"`
	Properties map[string]json.RawMessage `json:"properties"`
	Additional *bool                      `json:"additionalProperties"`
}

func loadSchema(t *testing.T) envelopeSchema {
	t.Helper()
	raw, err := os.ReadFile(filepath.Join(contractsDir, "envelope.schema.json"))
	if err != nil {
		t.Fatalf("read envelope schema: %v", err)
	}
	var s envelopeSchema
	if err := json.Unmarshal(raw, &s); err != nil {
		t.Fatalf("parse envelope schema: %v", err)
	}
	return s
}

func TestTypePatternMatchesSchema(t *testing.T) {
	raw, err := os.ReadFile(filepath.Join(contractsDir, "envelope.schema.json"))
	if err != nil {
		t.Fatal(err)
	}
	var s struct {
		Properties struct {
			Type struct {
				Pattern string `json:"pattern"`
			} `json:"type"`
		} `json:"properties"`
	}
	if err := json.Unmarshal(raw, &s); err != nil {
		t.Fatal(err)
	}
	if s.Properties.Type.Pattern != typePattern.String() {
		t.Fatalf("pattern drifted from the schema: schema %q, code %q", s.Properties.Type.Pattern, typePattern.String())
	}
}

func TestParseEveryContractExample(t *testing.T) {
	files, err := filepath.Glob(filepath.Join(contractsDir, "examples", "*.json"))
	if err != nil || len(files) == 0 {
		t.Fatalf("no examples found in %s (err %v)", contractsDir, err)
	}
	for _, f := range files {
		t.Run(filepath.Base(f), func(t *testing.T) {
			body, err := os.ReadFile(f)
			if err != nil {
				t.Fatal(err)
			}
			e, err := Parse(body)
			if err != nil {
				t.Fatalf("Parse: %v", err)
			}
			if want := strings.TrimSuffix(filepath.Base(f), ".json"); e.Type != want {
				t.Fatalf("type %q, file name says %q", e.Type, want)
			}
			if e.ID == uuid.Nil || e.Producer == "" || e.CorrelationID == "" || e.OccurredAt.IsZero() {
				t.Fatalf("fields not read: %+v", e)
			}
			if e.OccurredAt.Location() != time.UTC {
				t.Fatalf("occurredAt not normalised to UTC: %v", e.OccurredAt)
			}
		})
	}
}

func TestWrittenEnvelopeMatchesSchema(t *testing.T) {
	schema := loadSchema(t)
	tenant := "5d8e4f2a-1b3c-4d5e-9f60-718293a4b5c6"
	for name, tid := range map[string]*string{"with tenant": &tenant, "without tenant": nil} {
		t.Run(name, func(t *testing.T) {
			e, err := New("network.connection-requested.v1", "matching-network", "corr-1", tid,
				map[string]any{"requestId": "r1"}, time.Date(2026, 11, 29, 9, 15, 0, 0, time.FixedZone("IST", 5*3600+1800)))
			if err != nil {
				t.Fatal(err)
			}
			body, err := e.Marshal()
			if err != nil {
				t.Fatal(err)
			}
			var fields map[string]json.RawMessage
			if err := json.Unmarshal(body, &fields); err != nil {
				t.Fatal(err)
			}
			for _, req := range schema.Required {
				if _, ok := fields[req]; !ok {
					t.Errorf("required field %q missing in %s", req, body)
				}
			}
			for k := range fields {
				if _, ok := schema.Properties[k]; !ok && schema.Additional != nil && !*schema.Additional {
					t.Errorf("field %q is not in the schema", k)
				}
			}
			if _, ok := fields["tenantId"]; !ok {
				t.Errorf("tenantId must always be written (null when absent), like the .NET envelope")
			}
			var id string
			_ = json.Unmarshal(fields["id"], &id)
			if !regexp.MustCompile(`^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$`).MatchString(id) {
				t.Errorf("id %q is not a lower-case UUID", id)
			}
			var occurred string
			_ = json.Unmarshal(fields["occurredAt"], &occurred)
			if occurred != "2026-11-29T03:45:00Z" {
				t.Errorf("occurredAt = %q, want UTC RFC 3339", occurred)
			}

			back, err := Parse(body)
			if err != nil {
				t.Fatalf("round trip: %v", err)
			}
			if back.ID != e.ID || back.Type != e.Type || !back.OccurredAt.Equal(e.OccurredAt) ||
				(back.TenantID == nil) != (tid == nil) || string(back.Data) != string(e.Data) {
				t.Fatalf("round trip changed the envelope:\n%+v\n%+v", e, back)
			}
		})
	}
}

func TestParseReadsDotNetOffsetTimestamps(t *testing.T) {
	body := `{"id":"7a1c2e3d-4b5f-4a6e-8c7d-9e0f1a2b3c4d","type":"identity.profile-updated.v1",
		"occurredAt":"2026-11-29T14:45:00.1234567+05:30","producer":"identity-profile",
		"correlationId":"c","tenantId":null,"data":{},"extra":"ignored"}`
	e, err := Parse([]byte(body))
	if err != nil {
		t.Fatal(err)
	}
	want := time.Date(2026, 11, 29, 9, 15, 0, 123456700, time.UTC)
	if !e.OccurredAt.Equal(want) || e.TenantID != nil {
		t.Fatalf("got %v tenant %v", e.OccurredAt, e.TenantID)
	}
}

func TestParseRejectsInvalidEnvelopes(t *testing.T) {
	valid := map[string]any{
		"id": "7a1c2e3d-4b5f-4a6e-8c7d-9e0f1a2b3c4d", "type": "identity.profile-updated.v1",
		"occurredAt": "2026-11-29T09:15:00Z", "producer": "identity-profile",
		"correlationId": "c", "tenantId": nil, "data": map[string]any{},
	}
	cases := map[string]func(m map[string]any){
		"missing id":          func(m map[string]any) { delete(m, "id") },
		"nil id":              func(m map[string]any) { m["id"] = uuid.Nil.String() },
		"id not uuid":         func(m map[string]any) { m["id"] = "abc" },
		"bad type":            func(m map[string]any) { m["type"] = "Identity.ProfileUpdated" },
		"missing type":        func(m map[string]any) { delete(m, "type") },
		"missing occurredAt":  func(m map[string]any) { delete(m, "occurredAt") },
		"bad occurredAt":      func(m map[string]any) { m["occurredAt"] = "yesterday" },
		"blank producer":      func(m map[string]any) { m["producer"] = "  " },
		"missing correlation": func(m map[string]any) { delete(m, "correlationId") },
		"data array":          func(m map[string]any) { m["data"] = []int{1} },
		"data null":           func(m map[string]any) { m["data"] = nil },
		"missing data":        func(m map[string]any) { delete(m, "data") },
	}
	names := make([]string, 0, len(cases))
	for n := range cases {
		names = append(names, n)
	}
	sort.Strings(names)
	for _, name := range names {
		t.Run(name, func(t *testing.T) {
			m := map[string]any{}
			for k, v := range valid {
				m[k] = v
			}
			cases[name](m)
			body, _ := json.Marshal(m)
			if _, err := Parse(body); !errors.Is(err, ErrInvalidEnvelope) {
				t.Fatalf("want ErrInvalidEnvelope, got %v", err)
			}
		})
	}
	for _, body := range []string{"", "not json", "[]", `{"id":1}`, `{} {}`} {
		if _, err := Parse([]byte(body)); !errors.Is(err, ErrInvalidEnvelope) {
			t.Errorf("Parse(%q): want ErrInvalidEnvelope, got %v", body, err)
		}
	}
}

func TestNewValidatesInput(t *testing.T) {
	now := time.Now()
	if _, err := New("bad", "p", "c", nil, map[string]any{}, now); err == nil {
		t.Error("invalid type accepted")
	}
	if _, err := New("a.b.v1", " ", "c", nil, map[string]any{}, now); err == nil {
		t.Error("blank producer accepted")
	}
	if _, err := New("a.b.v1", "p", "", nil, map[string]any{}, now); err == nil {
		t.Error("empty correlation id accepted")
	}
	if _, err := New("a.b.v1", "p", "c", nil, []int{1}, now); err == nil {
		t.Error("non-object data accepted")
	}
	a, _ := New("a.b.v1", "p", "c", nil, struct{}{}, now)
	b, _ := New("a.b.v1", "p", "c", nil, struct{}{}, now)
	if a.ID == b.ID {
		t.Error("ids must be unique")
	}
}

func TestTimestampDecodesEscapedStrings(t *testing.T) {
	var v struct {
		At Timestamp `json:"at"`
	}
	for _, raw := range []string{
		`{"at":"2026-11-29T15:56:34.5\u002B05:30"}`,
		`{"at":"2026-11-29T10:26:34.5Z"}`,
		`{"at":"2026-11-29T10:26:34.5+00:00"}`,
	} {
		if err := json.Unmarshal([]byte(raw), &v); err != nil {
			t.Fatalf("%s: %v", raw, err)
		}
		if want := time.Date(2026, 11, 29, 10, 26, 34, 500000000, time.UTC); !v.At.Equal(want) {
			t.Fatalf("%s: got %v", raw, v.At)
		}
	}
	// The reason Timestamp exists: plain time.Time cannot decode the escaped form.
	var plain struct {
		At time.Time `json:"at"`
	}
	if err := json.Unmarshal([]byte(`{"at":"2026-11-29T10:26:34.5\u002B00:00"}`), &plain); err == nil {
		t.Fatal("time.Time decoded an escaped '+'; the Timestamp workaround may no longer be needed")
	}
	for _, raw := range []string{`{"at":"soon"}`, `{"at":5}`} {
		if err := json.Unmarshal([]byte(raw), &v); err == nil {
			t.Fatalf("%s accepted", raw)
		}
	}
	out, _ := json.Marshal(Timestamp{time.Date(2026, 11, 29, 15, 56, 0, 0, time.FixedZone("IST", 19800))})
	if string(out) != `"2026-11-29T10:26:00Z"` {
		t.Fatalf("marshal %s", out)
	}
}
