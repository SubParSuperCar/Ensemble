#!/bin/sh
# Hosts a dedicated session with the first executable and joins it headless with the second, then checks that both
# loaded the world and that neither logged an error. Godot's own ERROR lines don't count: clean runs print some too.
# Usage: session-smoke.sh <host executable> <client executable>
set -eu

# perl, as macOS has no timeout(1)
run() {
	perl -e 'alarm shift; exec @ARGV' 180 "$@"
}

fail() {
	for log in host.log client.log; do
		echo "--- ${log}" >&2
		tail -50 "${log}" >&2
	done

	# Shown on the run's summary, too
	echo "::error title=Session smoke test::${1}"
	exit 1
}

# A capped frame rate makes --quit-after a duration, so the host outlives the client (45 s against 15 s)
run "${1}" --headless --max-fps 60 --quit-after 2700 -- --port=7777 --password=smoke > host.log 2>&1 &
host=$!

# A client that joins before the host listens fails, and which one starts faster is up to the runner
waited=0

until grep -qE 'Started "?EnetSession' host.log; do
	[ "${waited}" -lt 90 ] || fail "the host didn't listen within ${waited} s"

	sleep 1
	waited=$((waited + 1))
done

run "${2}" --headless --max-fps 60 --quit-after 900 -- --join=127.0.0.1:7777 --password=smoke --name=Smoke \
	> client.log 2>&1 || fail "the client exited with ${?}"

wait "${host}" || fail "the host exited with ${?}"

grep -qE 'Instantiated and added "?WorldHandle' host.log || fail "the host didn't load the world"
grep -qE 'Registered "?Peer\(.*displayName=Smoke' host.log || fail "the host didn't register the client"
grep -q 'Received every snapshot from the host' client.log || fail "the client didn't receive the world"
! grep -E '\[(ERR|FTL)\]' host.log client.log || fail "an error was logged"
