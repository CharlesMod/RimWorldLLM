# Nexus page images

Designed cards built from real model output (Campfire-26B, a test colony's harness samples; labels name the kind of line, not invented speakers).
Rebuild after editing `src/*.html`:

```bash
C="/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"   # or google-chrome
for x in "main 1280,720" "banner 1920,540" "journal 1600,760" "hardware 1600,900"; do set -- $x
  "$C" --headless=new --hide-scrollbars --force-device-scale-factor=1 --window-size=$2 --screenshot=$1.png "file://$PWD/src/$1.html"; done
```

`main.png` is also `Mod/About/Preview.png` (the game's mod list and the Nexus tile). Fonts: DIN Condensed, Avenir Next, Georgia (macOS).
