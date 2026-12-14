#!/usr/bin/env bash
# Builds the Linux dedicated server from this checkout in Docker (ServerBuild): Build/LinuxServer/GoF2Server.x86_64.
# Needs Docker and a Unity account: UNITY_EMAIL / UNITY_PASSWORD (a Personal licence, activated for the build and returned
# afterwards). The editor image (docker/editor.Dockerfile) is built on first use for ProjectSettings/ProjectVersion.txt's
# version; the import cache is the Docker volume gof2-server-library (the first build imports every asset). The Unity log
# is Logs/server-build.log. GOF2_BUILD_VERSION, when set, is the build's shown version (BuildVersionStamp), so the image can
# match a release's other builds; else the commit's time.
set -euo pipefail
cd "$(dirname "$0")/.."
: "${UNITY_EMAIL:?set UNITY_EMAIL and UNITY_PASSWORD}" "${UNITY_PASSWORD:?set UNITY_EMAIL and UNITY_PASSWORD}"
read -r VERSION CHANGESET < <(sed -n 's/^m_EditorVersionWithRevision: \([^ ]*\) (\(.*\))/\1 \2/p' ProjectSettings/ProjectVersion.txt)
IMAGE="gof2-editor:$VERSION"
docker image inspect "$IMAGE" >/dev/null 2>&1 ||
  docker build -t "$IMAGE" --build-arg VERSION="$VERSION" --build-arg CHANGESET="$CHANGESET" -f docker/editor.Dockerfile docker
docker volume create gof2-server-library >/dev/null
owner="$(id -u):$(id -g)"
# An interrupted job leaves its activation home available for an explicit return, never a second build.
label="gof2.unity-home=$VERSION-$(id -u)"
pending=$(docker volume ls -q --filter "label=$label")
activated=false
if [[ ${1:-} == --return-only ]]; then
  home=${2:?provide the volume name from the interrupted job}
  grep -Fxq -- "$home" <<<"$pending" || { echo "Unknown activation volume for this editor and user" >&2; exit 1; }
  inuse=$(docker ps -aq --filter "volume=$home")
  [[ -z $inuse ]] || { echo "Activation volume still in use" >&2; exit 1; }
  activated=true
else
  if [[ -n $pending ]]; then
    printf 'Outstanding activation volumes for this editor and user:\n%s\nAfter the job stops, run %s --return-only VOLUME before rebuilding.\n' "$pending" "$0" >&2
    exit 1
  fi
  home=$(docker volume create --label "$label")
fi
common=(--rm --shm-size 2g --user "$owner" --hostname gof2-builder -e HOME=/tmp/home)
licence=("${common[@]}" -v "$home:/tmp/home" -e UNITY_EMAIL -e UNITY_PASSWORD)

finish() {
  local rc=$? rr=0
  trap - EXIT
  if "$activated"; then
    docker run "${licence[@]}" "$IMAGE" bash -c '
      if test -f "$HOME/.gof2-returned"; then exit 0; fi
      /opt/unity/Editor/Unity -batchmode -nographics -quit -returnlicense -username "$UNITY_EMAIL" -password "$UNITY_PASSWORD" \
        -projectPath /tmp/licence -logFile /tmp/return.log
      result=$?
      grep -iE "returned|error" /tmp/return.log
      if test "$result" = 0; then touch "$HOME/.gof2-returned" || exit 1; fi
      exit "$result"' || rr=$?
  fi
  if (( rr != 0 )); then
    echo "Unity licence return failed ($rr). Preserved $home. Retry with $0 --return-only $home" >&2
  elif ! docker volume rm "$home" >/dev/null; then
    echo "Could not remove activation volume $home. Retry cleanup with $0 --return-only $home" >&2
    rr=1
  fi
  if (( rc != 0 )); then exit "$rc"; fi
  exit "$rr"
}
trap finish EXIT
if "$activated"; then exit 0; fi
docker run --rm -v gof2-server-library:/library -v "$home:/tmp/home" "$IMAGE" chown "$owner" /library /tmp/home
mkdir -p Build/LinuxServer Logs
docker run "${licence[@]}" "$IMAGE" bash -c '
  /opt/unity/Editor/Data/Resources/Licensing/Client/Unity.Licensing.Client --activate-all --include-personal \
    --username "$UNITY_EMAIL" --password "$UNITY_PASSWORD" > /tmp/activate.log 2>&1 || { cat /tmp/activate.log; exit 1; }'
activated=true

# The project gets a private copy of the activated home. Its writes cannot reach the licence return process.
docker run "${common[@]}" -e GOF2_BUILD_VERSION -v "$home:/activated:ro" \
  -v "$PWD:/project" -v gof2-server-library:/project/Library "$IMAGE" bash -ec '
    mkdir -p "$HOME"
    cp -R /activated/. "$HOME/"
    rm -f /project/Library/*.pid   # Burst / ILPP server pids from the last container: stale here
    exec /opt/unity/Editor/Unity -batchmode -nographics -quit -projectPath /project -buildTarget Linux64 -standaloneBuildSubtarget Server \
      -executeMethod GoF2Remake.EditorTools.ServerBuild.Batch -logFile /project/Logs/server-build.log'
echo "Server build completed. Unity licence return pending."
ls -la Build/LinuxServer
