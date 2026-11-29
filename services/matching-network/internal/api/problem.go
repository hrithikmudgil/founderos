package api

import (
	"encoding/json"
	"net/http"
)

// Problem is an RFC 7807 application/problem+json body with the same fields as the .NET services
// (type, title, status, detail, instance, correlationId; errors for validation failures).
type Problem struct {
	Type          string              `json:"type"`
	Title         string              `json:"title"`
	Status        int                 `json:"status"`
	Detail        string              `json:"detail,omitempty"`
	Instance      string              `json:"instance,omitempty"`
	CorrelationID string              `json:"correlationId,omitempty"`
	Errors        map[string][]string `json:"errors,omitempty"`
}

// problemTypes are the RFC 9110 links ASP.NET Core uses as `type`, so clients see the same values.
var problemTypes = map[int]string{
	400: "https://tools.ietf.org/html/rfc9110#section-15.5.1",
	401: "https://tools.ietf.org/html/rfc9110#section-15.5.2",
	403: "https://tools.ietf.org/html/rfc9110#section-15.5.4",
	404: "https://tools.ietf.org/html/rfc9110#section-15.5.5",
	405: "https://tools.ietf.org/html/rfc9110#section-15.5.6",
	409: "https://tools.ietf.org/html/rfc9110#section-15.5.10",
	500: "https://tools.ietf.org/html/rfc9110#section-15.6.1",
	503: "https://tools.ietf.org/html/rfc9110#section-15.6.4",
}

// writeProblem writes a problem with the standard title for status unless title is given.
func writeProblem(w http.ResponseWriter, r *http.Request, status int, title, detail string) {
	writeProblemBody(w, r, Problem{Status: status, Title: title, Detail: detail})
}

// writeValidation writes HTTP 400 with an errors object keyed by field, like ASP.NET Core.
func writeValidation(w http.ResponseWriter, r *http.Request, errs map[string][]string) {
	writeProblemBody(w, r, Problem{Status: http.StatusBadRequest, Title: "One or more validation errors occurred.", Errors: errs})
}

func writeProblemBody(w http.ResponseWriter, r *http.Request, p Problem) {
	if p.Title == "" {
		p.Title = http.StatusText(p.Status)
	}
	if p.Type == "" {
		p.Type = problemTypes[p.Status]
		if p.Type == "" {
			p.Type = "about:blank"
		}
	}
	p.Instance = r.URL.Path
	p.CorrelationID = CorrelationIDFrom(r.Context())
	w.Header().Set("Content-Type", "application/problem+json")
	w.WriteHeader(p.Status)
	_ = json.NewEncoder(w).Encode(p)
}

func writeJSON(w http.ResponseWriter, status int, v any) {
	w.Header().Set("Content-Type", "application/json; charset=utf-8")
	w.WriteHeader(status)
	_ = json.NewEncoder(w).Encode(v)
}
