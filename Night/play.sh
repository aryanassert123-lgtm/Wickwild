#!/bin/bash
# Runs inside the Unity image. Never writes the licence data into Results: that folder becomes public.
set +x
cd /game
apt-get update -qq >/dev/null 2>&1; apt-get install -y -qq libgl1-mesa-dri mesa-vulkan-drivers imagemagick >/dev/null 2>&1
client=$(find /opt/unity -name Unity.Licensing.Client -type f | head -1)
login=(--username "$UNITY_EMAIL" --password "$UNITY_PASSWORD")
ok=0
for try in 1 2 3; do
  "$client" --activate-ulf --include-personal "${login[@]}" >/tmp/licence.log 2>&1 && { ok=1; break; }
  sleep $((try * 20))
done
echo "licence: $([ $ok = 1 ] && echo active || echo FAILED)" | tee Results/summary.txt
# Why it failed, without the login.
[ $ok = 1 ] || grep -iE "error|fail|denied|invalid|verif" /tmp/licence.log | grep -avF -e "$UNITY_EMAIL" -e "$UNITY_PASSWORD" | cut -c1-200 | head -5 | tee -a Results/summary.txt
giveback() { "$client" --return-ulf "${login[@]}" >/dev/null 2>&1; }
trap giveback EXIT
[ $ok = 1 ] || exit 1
mkdir -p Temp Shots Results/shots

# One line in run.txt: name minutes Class.Method [NAME=value ...]
while read -r name minutes method vars; do
  [[ -z "$name" || "$name" == \#* ]] && continue
  touch /tmp/before; start=$(date +%s)
  env -u UNITY_EMAIL -u UNITY_PASSWORD $vars timeout -k 20 "${minutes}m" unity-editor -projectPath /game -executeMethod "$method" -logFile "/tmp/$name.log" >/dev/null 2>&1 </dev/null
  code=$?
  echo "$name ($method $vars): exit $code after $(( $(date +%s) - start )) s" | tee -a Results/summary.txt
  # Only the lines of the tests and errors of the game leave this place.
  grep -aE '^[A-Z]{2,7} |error CS|^[A-Za-z]*Exception|^  at |GfxDevice|Renderer:|Version:  ' "/tmp/$name.log" | grep -avF -e "$UNITY_EMAIL" -e "$UNITY_PASSWORD" | awk '!x[$0]++' | cut -c1-1500 | head -400 > "Results/$name.txt"
  [ $code = 0 ] || tail -40 "/tmp/$name.log" | grep -avF -e "$UNITY_EMAIL" -e "$UNITY_PASSWORD" | cut -c1-400 >> "Results/$name.txt"
  find Shots -name '*.png' -newer /tmp/before | while read -r p; do convert "$p" -resize '1600x>' -quality 82 "Results/shots/$name-$(basename "${p%.png}").jpg"; done
done < Night/run.txt
exit 0
