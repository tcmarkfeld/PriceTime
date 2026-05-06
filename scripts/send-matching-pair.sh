#!/usr/bin/env bash
set -euo pipefail

# Usage:
#   ./scripts/send-matching-pair.sh [instrument] [price] [quantity]
# Example:
#   ./scripts/send-matching-pair.sh BTC/USD 100.0 1.0

INSTRUMENT="${1:-BTC/USD}"
PRICE="${2:-100.0}"
QUANTITY="${3:-1.0}"

if ! command -v docker >/dev/null 2>&1; then
  echo "docker command not found" >&2
  exit 1
fi

KAFKA_CONTAINER="$(docker compose -f /Users/tcmarkfeld/source/repos/PriceTime/docker-compose.yml ps -q kafka)"
if [[ -z "${KAFKA_CONTAINER}" ]]; then
  echo "kafka container not running. start with: docker compose up -d" >&2
  exit 1
fi

SELL_ID="S$(date +%s)"
BUY_ID="B$(date +%s)"
NOW_UTC="$(date -u +%Y-%m-%dT%H:%M:%SZ)"

SELL_MSG=$(cat <<JSON
{"orderId":"${SELL_ID}","instrument":"${INSTRUMENT}","side":"Sell","type":"Limit","price":${PRICE},"quantity":${QUANTITY},"timestamp":"${NOW_UTC}"}
JSON
)

BUY_MSG=$(cat <<JSON
{"orderId":"${BUY_ID}","instrument":"${INSTRUMENT}","side":"Buy","type":"Limit","price":${PRICE},"quantity":${QUANTITY},"timestamp":"${NOW_UTC}"}
JSON
)

printf '%s\n' "$SELL_MSG" | docker exec -i "${KAFKA_CONTAINER}" kafka-console-producer --bootstrap-server localhost:9092 --topic order-submissions >/dev/null
printf '%s\n' "$BUY_MSG" | docker exec -i "${KAFKA_CONTAINER}" kafka-console-producer --bootstrap-server localhost:9092 --topic order-submissions >/dev/null

echo "Published matching pair to order-submissions"
echo "  instrument: ${INSTRUMENT}"
echo "  sell order: ${SELL_ID}"
echo "  buy order:  ${BUY_ID}"
