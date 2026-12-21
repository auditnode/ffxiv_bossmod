# E4S (Eden's Gate: Sepulture Savage) solo module: project log

Result: **solo clear on Dark Knight**, 2026-12-20, with Boss Mod build 7.5.8.1011 (final build 7.5.8.1012).

## Where things live

| What | Where |
|---|---|
| Code (source of truth) | https://github.com/auditnode/ffxiv_bossmod, branch `e4s-solo-warrior` (PR #1 into the fork's master, open) |
| Dalamud custom repo URL | `https://raw.githubusercontent.com/auditnode/ffxiv_bossmod/e4s-solo-warrior/repo.json` |
| Module files | `BossMod.Modules/Shadowbringers/Raid/E04STitan/` (`E04STitan.cs`, `E04STitanEnums.cs`, `E04STitanMechanics.cs`, `E04STitanSolo.cs`) |
| Framework changes | `BossMod/BossModule/AIHints.cs` (`ForbiddenActions`), `BossMod/Framework/ActionManagerEx.cs` (UseAction hooks refuse forbidden actions) |
| Original specs | `TITAN.txt` (Warrior plan), `DRK.txt` (Dark Knight plan), both in this folder |
| Replays (recorded by Boss Mod) | `~/Library/Application Support/XIV on Mac/pluginConfigs/BossMod/replays/` |
| Replay analysis scripts | `raid-notes/replay-tools/` (this folder) |
| Full conversation transcript | `~/.claude/projects/-Users-Dan-Projects-ffxiv-bossmod-master/30b582d0-b3bd-4bc0-b2b7-58ff7d2d6e2c.jsonl` |

This local folder (`ffxiv_bossmod-master`) is an unzipped download, **not** a git checkout. The working clone was in a temp folder; to work again, clone fresh:
`git clone -b e4s-solo-warrior https://github.com/auditnode/ffxiv_bossmod`

## Build and release pipeline

- No local .NET is needed. Pushing to `e4s-solo-warrior` runs the GitHub Actions workflow "Build dev plugin zip". It compiles, publishes the rolling release `e4s-latest`, and a bot commits a `repo.json` version bump (`7.5.8.10xx [skip ci]`).
- Because the bot commits after every push: **pull (rebase) before pushing again.**
- The build treats warnings as errors and enforces IDE style rules. `.cs` files in the fork are **CRLF with a UTF-8 BOM**.
- Dalamud picks up the new version from the repo URL above. The raw GitHub file can lag a minute or two.

## How we worked

1. You described the fight and the plan (TITAN.txt, then DRK.txt) and tested in game.
2. After each attempt, Claude read the newest Boss Mod replay. Replays are `BLCB` + a brotli-compressed binary stream; decompress with `tail -c +5 file.log | brotli -d > file.bin`. The scripts in `replay-tools/` pull out casts, targets hit, knockbacks and player movement.
3. Claude matched the death or mistake to the cause in the module, fixed it, pushed, and waited for CI. You updated in Dalamud and tried again.

The replays answered almost everything: exact timings (cactbot was within ~0.2s), knockback distances, which tile a mechanic used, where you stood every frame.

### Replay scripts
- `scan.py <bin> ''`: dumps casts (CST+/CST!), deaths, icons, targetability as text.
- `tl.py <bin> scan.py`: the same as a timeline, filtered, times relative to the pull.
- `kb.py <bin> 4113,4136`: event casts with every target hit and effect codes (damage, knockback).
- `cst.py <bin> 4113`: cast starts with location, rotation and cast time.
- `geo.py`, `geo2.py`: player displacement and direction for each Geocrush (template for measuring any knockback).
Run with `python3 -I`. IDs are hex action IDs from `E04STitanEnums.cs`.

## Timeline of fixes

1. **Module created** from TITAN.txt: all mechanics, a solo Warrior plan (Arm's Length on knockbacks, mitigation tied to each hit, positioning through AI goal and forbidden zones).
2. **Dalamud install**: set up the CI release and `repo.json` so the fork installs as its own plugin; fixed the repo URL.
3. **Tectonic Uplift**: positioning for the final spot.
4. **Dark Knight plan** from DRK.txt: Living Dead for the big Tectonic Uplift set, Living Shadow + Salted Earth to break the Granite Gaol.
5. **Living Shadow came off cooldown ~1s after the gaol**. VBM plans are ignored while VBM AI is on, and RotationSolver's timeline import only works with BossModReborn. Fix: a framework hook (`AIHints.ForbiddenActions`) that refuses Living Shadow/Salted Earth from *any* plugin until they will be ready for the gaol (Entombment = Rock Throw + 10.1s).
6. **Targeting prompts**: on-screen reminders to switch RotationSolver to Manual before the gaol and back to Auto after.
7. **Dual Earthen Fists**: the AI ran into the 10y punch in the middle. Fix: avoid the punch, stand 11.5y toward the far corner.
8. **Earthen Fist + Weight of the Land**: predict both slams from Titan Maximum's cast, wait on the side the first slam misses, finish on a tile clear of Weight of the Land.
9. **Death after Plate Fracture** (second Earthen Fist): broken quadrants stayed marked as holes after the floor was rebuilt, so the AI had no safe square and stood in the slam. Fix: the floor counts as restored when Tumult starts casting; the tile planner also avoids Evil Earth. **This build cleared.**
10. **Cleanup**: Geocrush knockback set to the measured 30y; Edge of Shadow is used at 9,000+ MP while Living Shadow is held.

## Not tested in game

The 30y Geocrush value and the Edge of Shadow MP spending (build 1012).

## Doing this for another raid

Same recipe:
1. Write a TITAN.txt-style plan.
2. Pull once with the AI on so Boss Mod records a replay.
3. Hand Claude the plan and the replay.

The ForbiddenActions hook and the CI release pipeline are reusable as-is.
