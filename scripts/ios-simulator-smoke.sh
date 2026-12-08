#!/usr/bin/env bash
set -euo pipefail

mode="${1:-}"
case "$mode" in
    ''|--render-probe|--gpu-probe) ;;
    *) echo 'Usage: ios-simulator-smoke.sh [--render-probe|--gpu-probe]' >&2; exit 2 ;;
esac

device="$(python3 - <<'PY'
import json, subprocess
devices = json.loads(subprocess.check_output(['xcrun', 'simctl', 'list', 'devices', 'available', '-j']))['devices']
for name in ('iPhone 17 Pro', 'iPhone 18 Pro', 'iPhone 17'):
    matches = [(runtime, item['udid']) for runtime, items in devices.items() for item in items
               if item['name'] == name and item['state'] == 'Shutdown']
    if matches:
        print(max(matches)[1])
        break
else:
    raise SystemExit('No idle supported iPhone simulator; existing sessions are left untouched')
PY
)"

configuration="${BUILD_CONFIGURATION:-Debug}"
case "$configuration" in Debug|Release) ;; *) echo 'Invalid BUILD_CONFIGURATION' >&2; exit 2 ;; esac
app="$(find "samples/Simple3D.Demo/bin/$configuration/net10.0-ios/iossimulator-arm64" \
    -maxdepth 2 -type d -name Simple3D.Demo.app -print -quit)"
test -n "$app" || { echo 'Built demo app bundle not found' >&2; exit 1; }
codesign --verify --deep --strict --verbose=2 "$app"

cleanup() {
    local result=$?
    trap - EXIT INT TERM
    xcrun simctl terminate "$device" dev.simple3d.gallery 2>/dev/null || true
    if ! xcrun simctl shutdown "$device"; then
        echo "Could not shut down test simulator $device" >&2
        if [ "$result" -eq 0 ]; then result=1; fi
    fi
    exit "$result"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

xcrun simctl boot "$device"
xcrun simctl bootstatus "$device" -b
xcrun simctl install "$device" "$app"
mkdir -p artifacts
if [ "$mode" = --gpu-probe ]; then
    SIMCTL_CHILD_SIMPLE3D_GPU_PROBE=1 xcrun simctl launch --console "$device" dev.simple3d.gallery \
        2>&1 | tee artifacts/ios-gpu-probe.log
    grep -q NATIVE_GPU_PROBE_PASS artifacts/ios-gpu-probe.log
    # A real SceneView: native view creation, composition, mode switching and reattachment.
    SIMCTL_CHILD_SIMPLE3D_GPU_VIEW_PROBE=1 xcrun simctl launch --console "$device" dev.simple3d.gallery \
        2>&1 | tee artifacts/ios-gpu-view-probe.log
    grep -q NATIVE_GPU_VIEW_PROBE_PASS artifacts/ios-gpu-view-probe.log
    exit 0
fi

if [ "$mode" = --render-probe ]; then
    SIMCTL_CHILD_SIMPLE3D_RENDER_PROBE=1 xcrun simctl launch --console "$device" dev.simple3d.gallery \
        2>&1 | tee artifacts/ios-render-probe.log
    grep -q NATIVE_RENDER_PROBE_PASS artifacts/ios-render-probe.log
    exit 0
fi
for scene in Equipment Telemetry Surface; do
    xcrun simctl terminate "$device" dev.simple3d.gallery 2>/dev/null || true
    SIMCTL_CHILD_SIMPLE3D_GALLERY_SCENE="$scene" xcrun simctl launch "$device" dev.simple3d.gallery
    visible=false
    for attempt in 1 2 3; do
        sleep 10
        xcrun simctl io "$device" screenshot "artifacts/ios-gallery-$scene.png"
        if "${PYTHON:-python3}" scripts/check-gallery-screenshot.py "artifacts/ios-gallery-$scene.png"; then
            visible=true
            break
        fi
        echo "$scene gallery is not visible after attempt $attempt" >&2
    done
    if [ "$visible" = false ]; then break; fi
done
if [ "$visible" = true ] && swift scripts/check-gallery-scenes.swift \
    artifacts/ios-gallery-{Equipment,Telemetry,Surface}.png; then
    exit 0
fi

echo 'Recent gallery simulator logs:' >&2
xcrun simctl spawn "$device" log show --last 5m --style compact \
    --predicate 'process CONTAINS "Simple3D"' 2>&1 | tail -100 || true
echo 'Recent gallery crash reports:' >&2
find "$HOME/Library/Logs/DiagnosticReports" -maxdepth 1 -iname '*Simple3D*' -mmin -15 \
    -print -exec head -100 {} \; 2>/dev/null || true
exit 1
