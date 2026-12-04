#!/usr/bin/env bash
set -euo pipefail

platform=$1
quantity=$2
output="$RUNNER_TEMP/recette"
source="$PWD/recette/multi-sites.xml"
mkdir -p "$output"
if [[ "$platform" == linux ]]; then
  # GTK lists the source directory in Recent after opening a file there.
  cp "$source" "$output/multi-sites.xml"
  source="$output/multi-sites.xml"
fi
dotnet LotSizing.Avalonia/bin/Release/net10.0/LotSizing.Avalonia.dll --recette "$source" "$output" "$quantity" >"$output/application.log" 2>&1 &
app=$!
trap 'kill "$app" 2>/dev/null || true' EXIT

wait_for() {
  for attempt in {1..60}; do
    if [[ -f "$output/$1" ]]; then return; fi
    if ! kill -0 "$app" 2>/dev/null; then cat "$output/application.log"; return 1; fi
    sleep 1
  done
  echo "Timed out waiting for $1"
  cat "$output/application.log"
  return 1
}

pick_linux() {
  local title=$1 path=$2 screenshot=$3
  local window
  window=$(timeout 25s xdotool search --sync --onlyvisible --name "$title" | head -n 1)
  xdotool windowactivate --sync "$window"
  sleep 1
  xdotool key --clearmodifiers ctrl+l
  sleep 1
  if [[ "$title" == 'Dossier de la copie' ]]; then
    # Select the newly used directory from Recent.
    xdotool mousemove --window "$window" 210 83 click --repeat 2 1
    sleep 1
    import -window "$window" "$screenshot"
    eval "$(xdotool getwindowgeometry --shell "$window")"
    xdotool mousemove --window "$window" "$((WIDTH-48))" "$((HEIGHT-23))" click 1
    sleep 1
    if xdotool search --onlyvisible --name "$title" | grep -Fxq "$window"; then
      xdotool key --clearmodifiers alt+s
      sleep 1
    fi
    if xdotool search --onlyvisible --name "$title" | grep -Fxq "$window"; then
      import -window "$window" "$output/gtk-after-confirm.png"
    fi
  else
    xdotool type --clearmodifiers --delay 35 "$path"
    sleep 0.5
    import -window "$window" "$screenshot"
    xdotool key --clearmodifiers Return
  fi
}

pick_macos() {
  local path=$1 screenshot=$2
  sleep 2
  screencapture -x "$screenshot"
  osascript - "$path" <<'APPLESCRIPT'
on run argv
    set filePath to item 1 of argv
    tell application "System Events"
        keystroke "g" using {command down, shift down}
        delay 0.5
        keystroke filePath
        delay 0.5
        key code 36
        delay 1
        key code 36
    end tell
end run
APPLESCRIPT
}

wait_for picker-open.ready
if [[ "$platform" == linux ]]; then
  pick_linux 'Ouvrir une instance LotSizing' "$source" "$output/selecteur-ouverture.png"
else
  pick_macos "$source" "$output/selecteur-ouverture.png"
fi

wait_for picker-save.ready
if [[ "$platform" == linux ]]; then
  pick_linux 'Dossier de la copie' "$output" "$output/selecteur-dossier.png"
else
  pick_macos "$output" "$output/selecteur-dossier.png"
fi

wait_for recette.txt
wait "$app"
cat "$output/recette.txt"
test -s "$output/avalonia.png"
