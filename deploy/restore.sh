#!/usr/bin/env bash
# Restore a backup into an empty stack. Stop the API first; this drops and recreates objects.
#
#   docker compose down          # keep the volume; do NOT use -v
#   BACKUP_PASSPHRASE='...' bash deploy/restore.sh backups/omnia-20261202T030000Z.dump.gz.enc
set -euo pipefail

cd "$(dirname "$0")/.."

if [[ $# -ne 1 ]]; then
  echo "usage: $0 <backup.dump.gz[.enc]>" >&2
  exit 2
fi

dump="$1"
test -s "$dump" || { echo "restore: $dump is missing or empty" >&2; exit 1; }

if [[ ! -f .env ]]; then
  echo "restore: .env not found" >&2
  exit 1
fi

set -a
# shellcheck disable=SC1091
source .env
set +a

: "${POSTGRES_USER:?POSTGRES_USER is required}"
: "${POSTGRES_DB:?POSTGRES_DB is required}"

echo "restore: this will replace the contents of database '${POSTGRES_DB}'."
read -r -p "Type the database name to continue: " confirmation
[[ "$confirmation" == "$POSTGRES_DB" ]] || { echo "restore: aborted" >&2; exit 1; }

restore_stream() {
  docker compose exec -T postgres pg_restore \
    --username "$POSTGRES_USER" \
    --dbname "$POSTGRES_DB" \
    --clean \
    --if-exists \
    --no-owner \
    --single-transaction
}

docker compose up -d postgres
docker compose exec -T postgres pg_isready --username "$POSTGRES_USER" --dbname "$POSTGRES_DB"

case "$dump" in
  *.enc)
    : "${BACKUP_PASSPHRASE:?BACKUP_PASSPHRASE is required for an encrypted backup}"
    openssl enc -d -aes-256-cbc -pbkdf2 -pass env:BACKUP_PASSPHRASE -in "$dump" \
      | gunzip -c \
      | restore_stream
    ;;
  *)
    gzip -t "$dump"
    gunzip -c "$dump" | restore_stream
    ;;
esac

docker compose up -d migrate api
echo "restore: complete; verify with curl -fsS http://127.0.0.1:${API_PORT:-8080}/ready"
