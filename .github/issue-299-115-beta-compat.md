# issue#299: game 0.115 Beta compatibility

Development candidate from the 114 hotfix (`b023be3f`). This is not confirmation
that the community-reported freeze has been reproduced or fixed.

## Reproduction and changes

Steam 0.115.0 (`5b7e59a8`, official sts2.dll SHA-256
`395DC11003EA6ABED934D9CE13CEC62C151715B30399A0D7805978A4E3BDBBF0`)
reproduces an initialization failure with the unmodified 114 hotfix. The game
still reports one loaded mod, but Entry.Init throws at CreatureCmd.Damage.MoveNext:
the old Fighting Spirit transpiler expects a single GetDamageResults call.
A source rebuild also finds four invalid HP-loss overrides.

- Both native calculations pass DamagePreviewTiming.None. The first determines hit
  effects; the second, after BeforeDamageReceived, actually settles damage. Restore
  Fighting Spirit to the native callback. Only the first call runs inside the mod's
  synchronous read-only scope. The original timing and the second call are untouched.
- Forward preview timing to the HP-loss guards. Indomitable, Activated Sapphire and
  Musashi Clone predict without committing. Alloy Plate keeps its player-turn rule.
- AttackCommand now owns nested-attacker cleanup and exposes SingleTarget. The mod
  does not read the removed field. No mod hook replaces BeforeSideTurnEnd, the new
  hook-action holds/flushes or the release of out-of-combat actions.
- The existing id passes ModIdValidator. The config still uses its existing user
  directory; nothing in the mod requires the new ModStorage API. No data relocation.
- Keep the 114 payment adapter. The audit now checks its cached delegate field,
  constructor, emitted stack and nested patch names. No external mod was loaded.

## Verification

Place the official game and Harmony DLLs in the ignored project lib directory.
Use a fresh output directory for the offline audit.

```powershell
dotnet build shin-getter-mod-godot/ShinGetterMod.csproj -c ExportRelease
$env:STS2_115_MOD_DLL = (Resolve-Path shin-getter-mod-godot/build/ShinGetterMod.dll).Path
$env:STS2_115_GAME_DIRECTORY = $gameDependencies
dotnet run --project tools/Issue287CompatibilityProbe -- --official-115 --dependencies $gameDependencies --run-output $auditOutput
dotnet build tools/Issue295CompatibilityProbe/Issue295CompatibilityProbe.csproj
& $godot451MonoConsole --headless --path tools/Issue295CompatibilityProbe --quit-after 1800
python shin-getter-mod-godot/tools/validate_b140_balance.py
```

- ExportRelease: zero warnings/errors. Offline audit: 468 game types, 1,006 members,
  1,083 override edges, 173 Harmony callbacks and seven transpilers, no failures.
  The offline report deliberately leaves four runtime checks open. Initialization
  and patch registration have separate observations below. Event history rollback
  and the injected fourth event option were not exercised here.
- Managed fixture: counter kill/non-kill, multihit interruption, attacker removal,
  Strength/Vigor, Alloy Plate on both sides, fourth-hit protection, single deferred
  damage, fatal protection, exception unwinding, immediate/poison forecasts,
  progress 25->26->27, prior migration checks, event faults and chest packet round trips.
  These are not live multiplayer or save-continuation tests.
- Uninstrumented candidate: official executable started, only ShinGetterMod loaded,
  82 cards registered. The existing 114 resource pack was reused for development;
  the candidate is not an exported or release-tested PCK.
- Combat: official executable, offline isolated profile, headless, only ShinGetterMod.
  Instrumented builds included a test-only in-process driver, never in the product.
  The release build skips scenario/autoslay. The driver stages BOWLBUGS_WEAK,
  controls target HP and logs actions, HP, removals, sequence lifetimes and rewards.
  Runtime reported IsReleaseGame=true and both play/drink registered as local commands.
  Use `play <hand Id.Entry> <current creature index>` for future runs; the first
  matching card is selected. A command returning success is not a pass.
- Earlier direct PlayCardAction queue controls: 114 on 115 failed initialization
  but reached rewards for Shining Spark, Star Slash and Strike last kills, and
  continued after nonlethal Shining Spark and a Spiral Drill kill with a survivor.
  No persistent hang in those five controls. Candidate direct queue cases: Shining
  Spark last/nonlethal, Star Slash last, Spiral Drill survivor. All four completed.
- Candidate native play cases, assessed separately: Strike last; Star Slash with
  another enemy, then Strike; Spiral Drill nonlethal (three hits), then Strike;
  Spiral Drill last (one hit). All four completed. Last kills ended combat with no
  target, idle queue and a visible enabled rewards proceed button. The observed
  Shining Spark and Star Slash sequence nodes were removed. The eight candidate
  traces matched the 142 target and 173 callback name pairs in the offline report.
- Raw headless logs include intermittent startup Invalid Task ID / dummy texture
  errors and exit resource warnings. No error between target setup and the recorded
  action/reward checks. Headless results do not establish rendered animation quality,
  audio, other-mod interactions, or explain all freezes. Request exact card, enemy,
  mode, mod list and a log from the failing session if the symptom persists.
