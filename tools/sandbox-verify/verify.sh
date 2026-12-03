#!/usr/bin/env bash
# Sandbox verification: restore (offline) + build + test the whole solution on Linux with Mono.
#
# Why: NuGet is unreachable in the sandbox this project was built in, so the real PackageReferences
# (NAudio, NVorbis, NAudio.Lame, OsuMemoryDataProvider, xunit) cannot be restored. This script builds a COPY of
# the tree with -p:SandboxStubs=true, which swaps those packages for API stubs / an xUnit shim and compiles
# against Mono's .NET 4.8 reference assemblies. It is NOT needed on Windows: there use `dotnet build` / VS.
#
# usage: tools/sandbox-verify/verify.sh [build|test|shots]   (default: build + test)
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
WORK="${SANDBOX_WORK:-/tmp/osu-sandbox-build}"
MODE="${1:-all}"

mkdir -p /tmp/emptyfeed
rm -rf "$WORK"; mkdir -p "$WORK"
tar -C "$ROOT" --exclude=bin --exclude=obj --exclude=.git -cf - . | tar -C "$WORK" -xf -
cd "$WORK"
cat > nuget.config <<XML
<?xml version="1.0" encoding="utf-8"?>
<configuration><packageSources><clear /><add key="local" value="/tmp/emptyfeed" /></packageSources></configuration>
XML

# Build every project in the solution (tests + shim/stub projects are reached through ProjectReferences).
PROJECTS=$(find src tests -name '*.csproj' | grep -v -e LazerDb | sort)   # LazerDb needs NuGet (Realm): CI only
for p in $PROJECTS; do
  dotnet restore "$p" -p:SandboxStubs=true --verbosity quiet
done
for p in $PROJECTS; do
  dotnet build "$p" -c Release --no-restore -p:SandboxStubs=true --nologo -v:q 2>&1 | grep -E "error|warning CS|Build succeeded|Warn|Error" || true
done

if [[ "$MODE" == "build" ]]; then exit 0; fi

RC=0
for t in tests/*/bin/Release/net48; do
  dll="$(ls "$t"/OsuBeatsnap.*.Tests.dll | head -1)"
  echo "=== $(basename "$dll") ==="
  if [[ "$dll" == *App.Tests.dll ]]; then
    xvfb-run -a -s "-screen 0 1280x1024x24" mono "$t/XunitShim.exe" "$dll" || RC=1
  else
    mono "$t/XunitShim.exe" "$dll" || RC=1
  fi
done
exit $RC
