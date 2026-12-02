#!/usr/bin/env bash
# Compressed (optionally encrypted) PostgreSQL backup for the compose stack.
#
#   BACKUP_DIR=/srv/omnia-backups BACKUP_RETENTION_DAYS=14 bash deploy/backup.sh
#   BACKUP_PASSPHRASE='...' bash deploy/backup.sh   # AES-256 at rest, .enc suffix
#
# RPO = the cron interval (default: daily). RTO = the restore drill in deploy/README.md.
set -euo pipefail

cd "$(dirname "$0")/.."

if [[ ! -f .env ]]; then
  echo "backup: .env not found; run from the repository root with a configured .env" >&2
  exit 1
fi

set -a
# shellcheck disable=SC1091
source .env
set +a

: "${POSTGRES_USER:?POSTGRES_USER is required}"
: "${POSTGRES_DB:?POSTGRES_DB is required}"

backup_dir="${BACKUP_DIR:-./backups}"
retention_days="${BACKUP_RETENTION_DAYS:-14}"
timestamp="$(date -u +%Y%m%dT%H%M%SZ)"
file="${backup_dir}/omnia-${timestamp}.dump.gz"

if [[ -n "${BACKUP_PASSPHRASE:-}" ]]; then
  file="${file}.enc"
fi

mkdir -p "$backup_dir"

dump() {
  docker compose exec -T postgres pg_dump \
    --username "$POSTGRES_USER" \
    --dbname "$POSTGRES_DB" \
    --format=custom \
    --no-owner
}

if [[ -n "${BACKUP_PASSPHRASE:-}" ]]; then
  dump | gzip -9 | openssl enc -aes-256-cbc -pbkdf2 -salt \
    -pass env:BACKUP_PASSPHRASE -out "$file"
else
  dump | gzip -9 > "$file"
  gzip -t "$file"
fi

# Fail loudly on a truncated or empty dump.
test -s "$file"

find "$backup_dir" -name 'omnia-*.dump.gz*' -type f -mmin +$((retention_days * 24 * 60)) -delete

if [[ -n "${BACKUP_REMOTE:-}" ]]; then
  # e.g. BACKUP_REMOTE="s3:omnia-backups/postgres" with rclone configured.
  rclone copy "$file" "$BACKUP_REMOTE"
fi

echo "backup: wrote $file ($(du -h "$file" | cut -f1))"
