#!/bin/sh
# Runs inside the --network none container. Prints one "EXIT <step>=<code>" line per step.
set -u
fail=0
step() {
    name=$1; shift
    echo "=== $name: $*"
    "$@"
    code=$?
    echo "EXIT $name=$code"
    [ "$code" -eq 0 ] || fail=1
}
echo "=== Network interfaces (expect only lo):"
ls /sys/class/net
for i in /sys/class/net/*; do [ "$(basename "$i")" = lo ] || { echo "Non-loopback interface $(basename "$i"), aborting"; exit 90; }; done
node -e 'const o=require("os").networkInterfaces();for(const[k,v]of Object.entries(o))for(const a of v)console.log(k,a.address,"internal="+a.internal)'
git -c safe.directory=/r1 -C /r1 rev-parse HEAD
step r1-dotnet-test dotnet test /r1/World.sln -c Release --no-build --nologo
cd /client || exit 91
step client-unit node --test tests/network.test.mjs tests/chunk.test.mjs
step client-integration node --test tests/network.integration.mjs
exit $fail
