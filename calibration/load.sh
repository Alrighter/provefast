#!/bin/bash
mkdir -p /tmp/l && cp -r /p/Lib /p/Bench /p/Runner /tmp/l/ && cd /tmp/l/Runner && dotnet restore > /tmp/load.log 2>&1
( while :; do dotnet build /tmp/l/Runner --no-restore --no-incremental -nodeReuse:false -o /tmp/load1 > /tmp/load.log 2>&1; sleep $((RANDOM % 6)); done ) &
while :; do
  len=$((5 + RANDOM % 56)); for ((k = RANDOM % 9; k > 0; k--)); do timeout $len sh -c 'head -c 64000000 /dev/urandom > /tmp/r$$; while :; do gzip -1 -c /tmp/r$$ > /dev/null; done' & done
  sleep $len; rm -f /tmp/r[0-9]*
done
