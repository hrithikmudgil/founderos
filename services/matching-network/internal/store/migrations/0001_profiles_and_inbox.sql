-- A-06: inbox for idempotent consumption and the public profile projection.

-- Same table as the .NET inbox (Founderos.Common AddInbox): one row per consumed event id.
CREATE TABLE processed_events (
    event_id     uuid         PRIMARY KEY,
    type         varchar(200) NOT NULL,
    processed_at timestamptz  NOT NULL
);

-- Read-only, intentionally cross-tenant projection of public profiles (ADR-0001), built from
-- identity.profile-updated.v1. No e-mail. One row per user; the latest updatedAt wins.
CREATE TABLE profiles (
    user_id            uuid        PRIMARY KEY,
    tenant_id          text        NULL,
    role               text        NOT NULL CHECK (role IN ('Founder', 'Investor', 'Mentor')),
    display_name       text        NOT NULL,
    city               text        NULL,
    bio                text        NULL,
    startup_name       text        NULL,
    sector             text        NULL,
    stage              text        NULL,
    team_size          integer     NULL,
    offers             text[]      NOT NULL DEFAULT '{}',
    asks               text[]      NOT NULL DEFAULT '{}',
    sectors            text[]      NOT NULL DEFAULT '{}',
    stages             text[]      NOT NULL DEFAULT '{}',
    ticket_min         bigint      NULL,
    ticket_max         bigint      NULL,
    geographies        text[]      NOT NULL DEFAULT '{}',
    completeness       integer     NOT NULL,
    profile_updated_at timestamptz NOT NULL,
    last_event_id      uuid        NOT NULL,
    projected_at       timestamptz NOT NULL
);

CREATE INDEX ix_profiles_role ON profiles (role);
