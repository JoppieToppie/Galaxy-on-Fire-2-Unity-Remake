#!/bin/bash
set -euo pipefail
shopt -s nullglob
S=${S:-$(dirname "$0")/..}
D=${D:-$S/obbdata/47947_GOF2CONTENT_ETC/assets/data/audio}
OUT=${OUT:-$S/unitypkg/Assets/Audio}
TMP=${TMP:-$S/audiotmp}
[[ -d "$D" ]] || { echo "no $D" >&2; exit 1; }
banks=("$D"/*.fsb)
(( ${#banks[@]} )) || { echo "no banks in $D" >&2; exit 1; }
# Isolate each extraction and publish the banks and their FEV together.
OUT=${OUT%/}
[[ -n "$OUT" && ! -L "$OUT" && ( ! -e "$OUT" || -d "$OUT" ) ]] || exit 1
mkdir -p -- "$TMP" "$(dirname "$OUT")"
[[ "$(realpath "$TMP")/" != "$(realpath -m "$OUT")/"* ]] || { echo "TMP must be outside OUT" >&2; exit 1; }
wavesDir=$(mktemp -d "$TMP/run.XXXXXXXX")
stage=
trap 'rm -rf -- "$wavesDir"; if [[ -n "$stage" ]]; then rm -rf -- "$stage"; fi' EXIT
stage=$(mktemp -d "$(dirname "$OUT")/.audio.XXXXXXXX")
if [[ -d "$OUT" ]]; then
  # Preserve Unity import settings and unrelated files. Each bank/*.ogg is generated.
  cp -a -- "$OUT/." "$stage/"
  find "$stage" -mindepth 2 -maxdepth 2 -type f -name '*.ogg' -delete
  rm -f -- "$stage/_FMOD_GOF2.fev.bytes"
fi
failed=0
for f in "${banks[@]}"; do
  bank=$(basename "$f" .fsb | sed -E 's/^FMOD_GOF2_?//')
  [[ -n "$bank" ]] || bank=MAIN
  [[ "$bank" != . && "$bank" != .. && ! -L "$stage/$bank" ]] || exit 1
  mkdir -- "$wavesDir/$bank"  # reject duplicate normalized names
  mkdir -p -- "$stage/$bank"
  "$S/vgm/vgmstream-cli" -S 0 -o "$wavesDir/$bank/?n.wav" "$f" > /dev/null
  waves=("$wavesDir/$bank"/*.wav)
  (( ${#waves[@]} )) || { echo "no waves for $bank" >&2; exit 1; }
  for w in "${waves[@]}"; do
    n=$(basename "$w" .wav)
    [[ ! -L "$stage/$bank/$n.ogg" ]] || exit 1
    if ffmpeg -nostdin -loglevel error -y -i "$w" -c:a libvorbis -q:a 5 "$stage/$bank/$n.ogg"; then
      rm "$w"
    else
      failed=1
    fi
  done
  echo "$bank ${#waves[@]}"
done
(( failed == 0 )) || exit 1
cp "$D/FMOD_GOF2.fev" "$stage/_FMOD_GOF2.fev.bytes"
while IFS= read -r -d '' meta; do
  [[ -f "${meta%.meta}" ]] || rm -- "$meta"
done < <(find "$stage" -mindepth 2 -maxdepth 2 -type f -name '*.ogg.meta' -print0)
if [[ -d "$OUT" ]]; then
  mv -T --exchange --no-copy -- "$stage" "$OUT"
else
  mv -T -- "$stage" "$OUT"
fi
echo AUDIO_DONE
