#!/usr/bin/env bash
set -euo pipefail

# Sends same orderId twice to test idempotency handling.
# Usage: ./scripts/send-duplicate-submit.sh [instrument] [price] [quantity]

INSTRUMENT="${1:-BTC/USD}"
PRICE="${2:-100.0}"
QUANTITY="${3:-1.0}"

KAFKA_CONTAINER="$(docker compose -f /Users/tcmarkfeld/source/repos/PriceTime/docker-compose.yml ps -q kafka)"
if [[ -z "${KAFKA_CONTAINER}" ]]; then
  echo "kafka container not running. start with: docker compose up -d" >&2
  exit 1
fi

ORDER_ID="D$(date +%s)"
NOW_UTC="$(date -u +%Y-%m-%dT%H:%M:%SZ)"

MSG=$(cat <<JSON
{"orderId":"${ORDER_ID}","instrument":"${INSTRUMENT}","side":"Buy","type":"Limit","price":${PRICE},"quantity":${QUANTITY},"timestamp":"${NOW_UTC}"}
JSON
)

printf '%s\n' "$MSG" | docker exec -i "${KAFKA_CONTAINER}" kafka-console-producer --bootstrap-server localhost:9092 --topic order-submissions >/dev/null
printf '%s\n' "$MSG" | docker exec -i "${KAFKA_CONTAINER}" kafka-console-producer --bootstrap-server localhost:9092 --topic order-submissions >/dev/null

echo "Published duplicate submit pair for orderId=${ORDER_ID}"
echo "Check host logs for duplicate warning; only one effective processing should occur."
