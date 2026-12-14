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
failed=0
for f in "${banks[@]}"; do
  bank=$(basename "$f" .fsb | sed -E 's/^FMOD_GOF2_?//')
  [[ -n "$bank" ]] || bank=MAIN
  mkdir -p "$TMP/$bank" "$OUT/$bank"
  "$S/vgm/vgmstream-cli" -S 0 -o "$TMP/$bank/?n.wav" "$f" > /dev/null
  waves=("$TMP/$bank"/*.wav)
  (( ${#waves[@]} )) || { echo "no waves for $bank" >&2; exit 1; }
  for w in "${waves[@]}"; do
    n=$(basename "$w" .wav)
    if ffmpeg -nostdin -loglevel error -y -i "$w" -c:a libvorbis -q:a 5 "$OUT/$bank/$n.ogg"; then
      rm "$w"
    else
      failed=1
    fi
  done
  echo "$bank ${#waves[@]}"
done
(( failed == 0 )) || exit 1
cp "$D/FMOD_GOF2.fev" "$OUT/_FMOD_GOF2.fev.bytes"
echo AUDIO_DONE
