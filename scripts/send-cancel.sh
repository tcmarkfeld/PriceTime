#!/usr/bin/env bash
set -euo pipefail

# Submits one resting order then sends cancellation for same orderId.
# Usage: ./scripts/send-cancel.sh [instrument] [price] [quantity]

INSTRUMENT="${1:-BTC/USD}"
PRICE="${2:-100.0}"
QUANTITY="${3:-1.0}"

KAFKA_CONTAINER="$(docker compose -f /Users/tcmarkfeld/source/repos/PriceTime/docker-compose.yml ps -q kafka)"
if [[ -z "${KAFKA_CONTAINER}" ]]; then
  echo "kafka container not running. start with: docker compose up -d" >&2
  exit 1
fi

ORDER_ID="C$(date +%s)"
NOW_UTC="$(date -u +%Y-%m-%dT%H:%M:%SZ)"

SUBMIT_MSG=$(cat <<JSON
{"orderId":"${ORDER_ID}","instrument":"${INSTRUMENT}","side":"Buy","type":"Limit","price":${PRICE},"quantity":${QUANTITY},"timestamp":"${NOW_UTC}"}
JSON
)

CANCEL_MSG=$(cat <<JSON
{"orderId":"${ORDER_ID}","instrument":"${INSTRUMENT}"}
JSON
)

printf '%s\n' "$SUBMIT_MSG" | docker exec -i "${KAFKA_CONTAINER}" kafka-console-producer --bootstrap-server localhost:9092 --topic order-submissions >/dev/null
sleep 1
printf '%s\n' "$CANCEL_MSG" | docker exec -i "${KAFKA_CONTAINER}" kafka-console-producer --bootstrap-server localhost:9092 --topic order-cancellations >/dev/null

echo "Published submit+cancel for orderId=${ORDER_ID}"
echo "Check order-updates for status=Cancelled on ${ORDER_ID}."
