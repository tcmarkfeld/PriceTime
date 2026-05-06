#!/usr/bin/env bash
set -euo pipefail

# Sends malformed JSON to verify worker handles parse failure gracefully.
# Usage: ./scripts/send-malformed.sh [topic]

TOPIC="${1:-order-submissions}"

KAFKA_CONTAINER="$(docker compose -f /Users/tcmarkfeld/source/repos/PriceTime/docker-compose.yml ps -q kafka)"
if [[ -z "${KAFKA_CONTAINER}" ]]; then
  echo "kafka container not running. start with: docker compose up -d" >&2
  exit 1
fi

printf '%s\n' '{ malformed-json ' | docker exec -i "${KAFKA_CONTAINER}" kafka-console-producer --bootstrap-server localhost:9092 --topic "${TOPIC}" >/dev/null

echo "Published malformed payload to ${TOPIC}"
echo "Expected: worker logs warning; host remains healthy."
