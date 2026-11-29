// Package config reads the service configuration from environment variables only (CLAUDE.md).
package config

import (
	"errors"
	"fmt"
	"sort"
	"strconv"
	"strings"
)

// Environment variable names (the same as the .NET services, Founderos.Common EnvNames).
const (
	EnvDBConnection  = "DB_CONNECTION"
	EnvRabbitMQURL   = "RABBITMQ_URL"
	EnvJWTIssuer     = "JWT_ISSUER"
	EnvJWTAudience   = "JWT_AUDIENCE"
	EnvJWTSigningKey = "JWT_SIGNING_KEY"
	EnvHTTPPort      = "HTTP_PORT"
)

// DefaultHTTPPort is the port in CLAUDE.md.
const DefaultHTTPPort = 8085

// MinSigningKeyLength matches the .NET services (HS256 needs at least 256 bits).
const MinSigningKeyLength = 32

// Config is the validated service configuration.
type Config struct {
	HTTPPort int
	// DBConnection is a pgx connection string, converted from the Npgsql form if needed.
	DBConnection string
	RabbitMQURL  string
	JWT          JWT
}

// JWT holds the token validation settings shared with the gateway and the other services.
type JWT struct {
	Issuer     string
	Audience   string
	SigningKey []byte
}

// Load reads and validates the configuration. It fails naming every missing or invalid variable,
// like FounderosSettings.Load in the .NET services. getenv is os.Getenv in production.
func Load(getenv func(string) string) (Config, error) {
	var missing, problems []string
	required := func(name string) string {
		v := strings.TrimSpace(getenv(name))
		if v == "" {
			missing = append(missing, name)
		}
		return v
	}

	cfg := Config{
		RabbitMQURL: required(EnvRabbitMQURL),
		JWT: JWT{
			Issuer:   required(EnvJWTIssuer),
			Audience: required(EnvJWTAudience),
		},
	}
	if db := required(EnvDBConnection); db != "" {
		conn, err := ToPgxConnString(db)
		if err != nil {
			problems = append(problems, fmt.Sprintf("%s: %v", EnvDBConnection, err))
		}
		cfg.DBConnection = conn
	}
	if key := getenv(EnvJWTSigningKey); key == "" {
		missing = append(missing, EnvJWTSigningKey)
	} else if len(key) < MinSigningKeyLength {
		problems = append(problems, fmt.Sprintf("%s must be at least %d characters", EnvJWTSigningKey, MinSigningKeyLength))
	} else {
		cfg.JWT.SigningKey = []byte(key)
	}

	cfg.HTTPPort = DefaultHTTPPort
	if raw := strings.TrimSpace(getenv(EnvHTTPPort)); raw != "" {
		port, err := strconv.Atoi(raw)
		if err != nil || port < 1 || port > 65535 {
			problems = append(problems, fmt.Sprintf("%s=%q is not a port number", EnvHTTPPort, raw))
		}
		cfg.HTTPPort = port
	}

	if len(missing) > 0 {
		problems = append([]string{"missing environment variables: " + strings.Join(missing, ", ")}, problems...)
	}
	if len(problems) > 0 {
		return Config{}, errors.New(strings.Join(problems, "; "))
	}
	return cfg, nil
}

// npgsqlKeys maps Npgsql connection-string keys (lower case) to libpq keywords.
var npgsqlKeys = map[string]string{
	"host": "host", "server": "host",
	"port":     "port",
	"database": "dbname", "db": "dbname",
	"username": "user", "user name": "user", "user id": "user", "userid": "user", "user": "user", "uid": "user",
	"password": "password", "pwd": "password", "psw": "password",
	"ssl mode": "sslmode", "sslmode": "sslmode",
	"timeout":          "connect_timeout",
	"application name": "application_name",
	"search path":      "search_path",
}

// npgsqlIgnored are Npgsql-only options with no libpq equivalent; they are dropped.
var npgsqlIgnored = map[string]bool{
	"pooling": true, "minimum pool size": true, "maximum pool size": true, "connection idle lifetime": true,
	"include error detail": true, "command timeout": true, "keepalive": true, "trust server certificate": true,
	"connection lifetime": true, "enlist": true, "multiplexing": true,
}

// ToPgxConnString accepts the DB_CONNECTION forms used in this repository and returns a string pgx
// understands. URLs (postgres://...) and libpq keyword strings (host=... dbname=...) pass through.
// The Npgsql form used by the .NET services ("Host=localhost;Port=5432;Database=matching_db;
// Username=svc_matching;Password=...") is converted, so every service can be configured the same way.
func ToPgxConnString(s string) (string, error) {
	s = strings.TrimSpace(s)
	if strings.HasPrefix(s, "postgres://") || strings.HasPrefix(s, "postgresql://") || !strings.Contains(s, ";") {
		return s, nil
	}
	params := map[string]string{}
	for _, part := range strings.Split(s, ";") {
		part = strings.TrimSpace(part)
		if part == "" {
			continue
		}
		k, v, ok := strings.Cut(part, "=")
		if !ok {
			return "", fmt.Errorf("%q is not key=value", part)
		}
		key := strings.ToLower(strings.TrimSpace(k))
		if npgsqlIgnored[key] {
			continue
		}
		pgKey, known := npgsqlKeys[key]
		if !known {
			return "", fmt.Errorf("unsupported connection-string key %q", strings.TrimSpace(k))
		}
		v = strings.TrimSpace(v)
		if pgKey == "sslmode" {
			v = sslMode(v)
		}
		params[pgKey] = v
	}
	if params["host"] == "" || params["dbname"] == "" {
		return "", errors.New("Host and Database are required")
	}
	keys := make([]string, 0, len(params))
	for k := range params {
		keys = append(keys, k)
	}
	sort.Strings(keys)
	parts := make([]string, 0, len(keys))
	for _, k := range keys {
		parts = append(parts, k+"="+quote(params[k]))
	}
	return strings.Join(parts, " "), nil
}

// sslMode converts Npgsql values (Disable, Prefer, Require, VerifyCA, VerifyFull) to libpq ones.
func sslMode(v string) string {
	switch strings.ToLower(v) {
	case "verifyca", "verify-ca":
		return "verify-ca"
	case "verifyfull", "verify-full":
		return "verify-full"
	default:
		return strings.ToLower(v)
	}
}

// quote writes a libpq keyword value: single-quoted, with backslash and quote escaped.
func quote(v string) string {
	r := strings.NewReplacer(`\`, `\\`, `'`, `\'`)
	return "'" + r.Replace(v) + "'"
}
