#!/usr/bin/env bash
# Creates a virtual Android device, starts it without a window and waits until it is ready.
#
#   IMAGE=<package of a system image> bash eng/ci/start-emulator.sh <name of the device>
#
# avdmanager and the emulator look for the devices in different folders when XDG_CONFIG_HOME is set, as it is on the runners of GitHub, so both
# get ANDROID_AVD_HOME. An emulator that ended is reported at once; one that never gets ready after EMULATOR_TIMEOUT seconds (600).
# Needs ANDROID_HOME. The log of the emulator is $RUNNER_TEMP/emulator.log.
set -euo pipefail
if [ $# -ne 1 ]; then
  echo "usage: IMAGE=<package> start-emulator.sh <name>" >&2
  exit 2
fi
name="$1"
log="${RUNNER_TEMP:-${TMPDIR:-/tmp}}/emulator.log"
adb="$ANDROID_HOME/platform-tools/adb"

export ANDROID_AVD_HOME="${ANDROID_AVD_HOME:-$HOME/.android/avd}"
mkdir -p "$ANDROID_AVD_HOME"
echo no | "$ANDROID_HOME/cmdline-tools/latest/bin/avdmanager" create avd --name "$name" --package "$IMAGE" --force
if [ ! -f "$ANDROID_AVD_HOME/$name.ini" ]; then
  echo "error: avdmanager wrote no device $name to $ANDROID_AVD_HOME" >&2
  exit 1
fi

# Started here, the server of adb does not keep the output of a later command open.
"$adb" start-server > /dev/null 2>&1
nohup "$ANDROID_HOME/emulator/emulator" -avd "$name" -no-window -no-audio -no-boot-anim -no-snapshot -gpu swiftshader_indirect > "$log" 2>&1 &
emulator=$!
end=$((SECONDS + ${EMULATOR_TIMEOUT:-600}))
# Without a device adb fails at once, so nothing here waits longer than its limit.
until [ "$(timeout 20 "$adb" shell getprop sys.boot_completed 2> /dev/null | tr -d '\r')" = 1 ]; do
  if ! kill -0 "$emulator" 2> /dev/null; then
    status=0
    wait "$emulator" || status=$?
    echo "error: the emulator ended with exit code $status before the device was ready" >&2
    tail -n 50 "$log" >&2
    exit 1
  fi
  if [ "$SECONDS" -ge "$end" ]; then
    echo "error: the device was not ready in time" >&2
    kill "$emulator" 2> /dev/null || true
    tail -n 50 "$log" >&2
    exit 1
  fi
  sleep 2
done
echo "The device $name is ready."
