# Security Policy

## Supported versions

The `v1.0` release line receives security fixes. The `main` branch is the integration branch for `v1.0_dev`
and `v1.1` work.

## Reporting a vulnerability

Do not open a public issue. Use GitHub's private security advisory flow for `Welazure/Omnia`, or contact the
maintainer directly with:

- the affected endpoint/component;
- reproduction steps;
- impact and any suggested fix.

Please allow time for a fix before public disclosure.

## Security evidence

The current controls, automated checks, residual risks, and change notes are in
[docs/security-review.md](docs/security-review.md). A focused register for device permission, sensitive
storage, and logs is in [docs/risk-register.md](docs/risk-register.md). Safe log examples and remediation
steps are in [docs/incident-log-examples.md](docs/incident-log-examples.md).

## Baseline expectations for deployments

- Use HTTPS for every non-loopback client URL.
- Generate unique `Jwt__Secret` and `POSTGRES_PASSWORD` values; never use the examples.
- Keep PostgreSQL on loopback or an internal network; do not publish port 5432.
- Run the `migrate` job before the API and keep `Database__MigrateOnStartup=false` for the API.
- Back up the database, test a restore, and alert on backup failure.
- Keep the reverse proxy's access log on `$uri`, not `$request_uri`, so hub tokens never reach logs.
