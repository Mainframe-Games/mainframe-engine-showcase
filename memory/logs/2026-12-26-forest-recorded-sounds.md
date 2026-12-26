---
summary: >-
  The Forest's sounds are CC0 recordings (Assets/Audio, cut by Tools/build_audio.py) instead of synthesis; the pond and
  the lake lap at their shores.
---

# 2026-12-26: recorded sounds in the Forest

Pushed to `main` without a pull request.

## What changed

- `Examples/Forest/Tools/build_audio.py` downloads 38 recordings from the Internet Archive (SHA-1 and CC0 licence checked)
  and cuts 117 OGG files from them, 3 MB: wind, leaves, brook, falls, shore, hearth, birds, steps on 11 surfaces, axe
  and falling tree. Each recording is in the Forest's `NOTICE.md`; a test compares the two.
- `ForestSoundBank` loads them. The synthesis (`ForestSynth`, `BirdSynth`, `WoodSynth`, `Dsp`) is gone. The birds are
  other species: a blue jay has the woodpecker's place in the pines.
- New: `ShoreSound`, water that laps at the closest point of the pond's and the lake's shore. The wind is 3 dB lower.

## Decisions

- Brogan asked for realistic CC0 sounds in place of the synthetic ones.
- Only sources whose licence field says CC0 and whose site allows automated downloads: the USC archive and The
  Designer's Choice collection on archive.org. freesound and OpenGameArt forbid it in `robots.txt`.
- The cuts and levels were chosen by spectrogram and measurement, not by ear.
- Missing as CC0 there: steps on moss and on sand, a whole tree fall, a woodpecker. `docs/design/forest.md#audio` says
  what stands in for them.
