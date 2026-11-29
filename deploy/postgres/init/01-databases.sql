-- Database-per-service: one database and one login role per service.
-- DEV-ONLY passwords. This file runs once, when the data volume is first created
-- (run `docker compose down -v` to re-run it).

CREATE ROLE svc_identity     LOGIN PASSWORD 'svc_identity_dev';
CREATE ROLE svc_product      LOGIN PASSWORD 'svc_product_dev';
CREATE ROLE svc_matching     LOGIN PASSWORD 'svc_matching_dev';
CREATE ROLE svc_notification LOGIN PASSWORD 'svc_notification_dev';
CREATE ROLE svc_ai           LOGIN PASSWORD 'svc_ai_dev';

CREATE DATABASE identity_db     OWNER svc_identity;
CREATE DATABASE product_db      OWNER svc_product;
CREATE DATABASE matching_db     OWNER svc_matching;
CREATE DATABASE notification_db OWNER svc_notification;
CREATE DATABASE ai_db           OWNER svc_ai;

-- A service role can connect only to its own database.
REVOKE CONNECT ON DATABASE identity_db     FROM PUBLIC;
REVOKE CONNECT ON DATABASE product_db      FROM PUBLIC;
REVOKE CONNECT ON DATABASE matching_db     FROM PUBLIC;
REVOKE CONNECT ON DATABASE notification_db FROM PUBLIC;
REVOKE CONNECT ON DATABASE ai_db           FROM PUBLIC;
