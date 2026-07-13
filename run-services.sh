#!/usr/bin/env bash
# Starts both services and waits for them to come up.
# Then, in another terminal: dotnet run --project src/TrainReservation.Client -- --demo
set -euo pipefail
cd "$(dirname "$0")"

command -v dotnet >/dev/null || export PATH="$HOME/.dotnet:$PATH"

cleanup() { echo; echo "Stopping services..."; kill 0; }
trap cleanup EXIT INT TERM

echo "Starting TrainService   (Service A) on http://localhost:5001 ..."
dotnet run --project src/TrainService.Api &

echo "Starting BookingService (Service B) on http://localhost:5002 ..."
dotnet run --project src/BookingService.Api &

for _ in $(seq 1 60); do
  a=$(curl -s -o /dev/null -w '%{http_code}' http://localhost:5001/health || true)
  b=$(curl -s -o /dev/null -w '%{http_code}' http://localhost:5002/health || true)
  if [ "$a" = "200" ] && [ "$b" = "200" ]; then
    echo
    echo "  Both services are up."
    echo "    Service A swagger: http://localhost:5001/swagger"
    echo "    Service B swagger: http://localhost:5002/swagger"
    echo
    echo "  Now run the client in another terminal:"
    echo "    dotnet run --project src/TrainReservation.Client -- --demo"
    echo
    echo "  Ctrl-C to stop both."
    break
  fi
  sleep 1
done

wait
