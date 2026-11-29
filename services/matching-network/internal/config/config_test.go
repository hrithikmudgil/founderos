package config

import (
	"strings"
	"testing"
)

func env(m map[string]string) func(string) string {
	return func(k string) string { return m[k] }
}

func validEnv() map[string]string {
	return map[string]string{
		EnvDBConnection:  "Host=localhost;Port=5432;Database=matching_db;Username=svc_matching;Password=svc_matching_dev",
		EnvRabbitMQURL:   "amqp://founderos:founderos_dev@localhost:5672/",
		EnvJWTIssuer:     "founderos",
		EnvJWTAudience:   "founderos-web",
		EnvJWTSigningKey: "dev-only-change-me-0123456789abcdef0123456789abcdef",
	}
}

func TestLoadValid(t *testing.T) {
	cfg, err := Load(env(validEnv()))
	if err != nil {
		t.Fatal(err)
	}
	if cfg.HTTPPort != 8085 {
		t.Errorf("default port %d", cfg.HTTPPort)
	}
	want := "dbname='matching_db' host='localhost' password='svc_matching_dev' port='5432' user='svc_matching'"
	if cfg.DBConnection != want {
		t.Errorf("DBConnection = %q", cfg.DBConnection)
	}
	if cfg.JWT.Issuer != "founderos" || cfg.JWT.Audience != "founderos-web" || len(cfg.JWT.SigningKey) < 32 {
		t.Errorf("JWT = %+v", cfg.JWT)
	}
}

func TestLoadNamesEveryMissingVariable(t *testing.T) {
	_, err := Load(env(map[string]string{}))
	if err == nil {
		t.Fatal("expected an error")
	}
	for _, name := range []string{EnvDBConnection, EnvRabbitMQURL, EnvJWTIssuer, EnvJWTAudience, EnvJWTSigningKey} {
		if !strings.Contains(err.Error(), name) {
			t.Errorf("error %q does not name %s", err, name)
		}
	}
}

func TestLoadRejectsShortKeyAndBadPort(t *testing.T) {
	m := validEnv()
	m[EnvJWTSigningKey] = "short"
	m[EnvHTTPPort] = "http"
	_, err := Load(env(m))
	if err == nil || !strings.Contains(err.Error(), "at least 32") || !strings.Contains(err.Error(), EnvHTTPPort) {
		t.Fatalf("got %v", err)
	}
	m = validEnv()
	m[EnvHTTPPort] = "9000"
	cfg, err := Load(env(m))
	if err != nil || cfg.HTTPPort != 9000 {
		t.Fatalf("port override: %v %v", cfg.HTTPPort, err)
	}
}

func TestToPgxConnString(t *testing.T) {
	cases := map[string]string{
		"postgres://u:p@h:5432/db": "postgres://u:p@h:5432/db",
		"postgresql://u@h/db":      "postgresql://u@h/db",
		"host=h dbname=db user=u":  "host=h dbname=db user=u",
		"Host=h;Database=db;":      "dbname='db' host='h'",
		"server=h; DB=db; User ID=u; Pwd=it's\\x; SSL Mode=VerifyFull; Pooling=true; Maximum Pool Size=5": `dbname='db' host='h' password='it\'s\\x' sslmode='verify-full' user='u'`,
		"Host=h;Database=db;Timeout=5;Application Name=matching":                                          "application_name='matching' connect_timeout='5' dbname='db' host='h'",
	}
	for in, want := range cases {
		got, err := ToPgxConnString(in)
		if err != nil || got != want {
			t.Errorf("ToPgxConnString(%q) = %q, %v; want %q", in, got, err, want)
		}
	}
	for _, bad := range []string{"Host=h;Database=db;Frobnicate=1", "Host=h;Port=1", "Host=h;Database", "Database=db;Port=1"} {
		if _, err := ToPgxConnString(bad); err == nil {
			t.Errorf("ToPgxConnString(%q) accepted", bad)
		}
	}
}
