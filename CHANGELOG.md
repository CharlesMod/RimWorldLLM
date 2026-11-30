# Changelog

## Unreleased

### Cheaper turns

- A conversation's next line re-reads only the new turns and the request: each turn said is its own message, with the request last.
- The narrator's replay of its recent turns snaps back to the newest two in one step, and long operation ids are left out of it
  and of its chronicle, so a snap re-reads less. Narrator turns prefill ~20% fewer tokens on average.
- Optional delta looks (`steward_delta_now`): the narrator sees only what changed since its last look. Much cheaper, but off by
  default, since the narrator then often ended its turn without a word to the player.
- `MindHarness turncost --set key=value` for A/B runs of mind settings.

## 2.2.0-alpha.2

The narrator plays better. Each change came from long stress runs on a fixed start, where the narrator alone ran a three-colonist
colony at top speed, and from asking why each colonist died.

### It knows how the game works

- A short guide of game rules rides along every turn: shelter first, a person is tended only in a bed (a sleeping spot counts),
  doors keep animals out, meleeing manhunters in the open is how colonists die, and the first week in order. The rest (raids,
  sieges, mechanoids, research order, biomes, trade, mood and food spirals) is in 37 lookup cards it reads on request (`lookup`).
- Playbook facts for what is true right now: someone without a bed under a roof, a single doctor, heatstroke or hypothermia,
  the first days of the colony.

### Facts that are true, results that are honest

- The digest shows food to eat apart from food stored, health conditions by name, who each alert is about, room temperatures,
  loose silver, and work in capability words. It is shorter (repeated and empty lines go).
- A call that changes nothing says so; a refusal gives its cause; a call refused before is counted across turns; each turn starts
  with a review of what the last turn's orders did.
- Player direction: orders keep a kind and a status, chat gets its own turn, a repeated request is named.

### Orders that do what was meant

- `job build` has a colonist finish a blueprint or frame (bring the materials, then build). Repair on an unfinished building points
  to it.
- Tending a person on the ground is refused with how to carry them to a bed; squad moves leave anyone carrying or tending the
  wounded to finish; the squad stays drafted while a manhunter hunts nearby.
- A squad sent to cover with nobody able to shoot is told to gang up or shut the door instead.
- Colonists' bodies go to graves; inspect and `job go` take a cell; a room plan skips a second stove when the colony already has
  one; work-type slips (Social, Animal, Bed rest) are read as the game's names.

### For developers

- A seam for a mind outside the mod, off by default: settings `mindMode`, `outsideMindUrl`, `stewardOn`, `colonistMindsOn`,
  `outsideTakeover`; `GET /events?since=N&wait=S` held open until an event lands (a final `closed` when the game ends); a `digest`
  event naming the sections that changed; `/health` shows whether an outside mind is attached.
- Mod.Tests is now a small smoke set; behaviour is judged by game runs.

## 2.2.0-alpha.1 (first public release)

The first public build, an alpha. Tested on Linux with NVIDIA cards (RTX 5080, Campfire-26B). Windows, macOS and AMD/Intel
builds are included but untested, and `easy-engine` is not code-signed yet.

### The narrator plays the colony

- With "Narrator plays" on, the narrator runs the colony the way a player would: food, beds, a dining room, defences, research,
  trade, without being asked. It acts through the tools below, a few calls a turn.
- **Memory between turns.** What it writes down is all it keeps: a charter (who it is and how it plays), the player's standing
  orders, lessons, a chronicle, then its goals and plan. They are shown every turn in a fixed order, so the engine reuses its cache.
  After its first turn it starts each turn with `review` (what is already done, what it does now).
- **A 64k window** when the engine offers one. The narrator asks the engine for its context size, a shared engine on another PC
  too, and asks again every 5 minutes if it could not tell.
- **Repeats.** A call repeated with the same arguments in one turn is told what the first one returned; a second repeat ends the
  turn. A refused call may be tried again once another call has succeeded.
- **Stress play** (Settings: "Stress play: narrator only, top speed"). Only the narrator uses the model: no pawn lines, thoughts,
  dreams, wants or commentary. With speed control on it runs the game at top speed, is told how many game hours its turns cost, and
  holds the game (`set_time pause`) to lay out builds or plan a fight. After 4 paused turns the game resumes on its own. A pause the
  game makes itself (a raid) wakes the narrator. Meant for testing how well the narrator plays.
- Fix: trading no longer fails with "Tradeable lacks AnyThing" when a trader's row held only worn or forbidden items.
- easyEngine: the engine no longer gives up the graphics card to RimWorld itself when RimWorld is started directly instead of
  through Steam.

### cheaper turns (prompt caching)

The narrator and the colonists now re-read far less of their prompts each turn, so the engine reuses its cache instead of starting over.
Measured with `MindHarness turncost` (20 cycles, narrator playing, Campfire-26B on an RTX 5080), before and after:
- **Narrator:** tokens re-read fell 52% (cache hit 92.5% to 97.3%). The tool list is now the same every turn; what is usable right now
  is one "AVAILABLE NOW" line at the end, and a tool that is not available is refused with a reason.
- **Spoken lines:** tokens re-read fell 42% (cache hit 47% to 69%). Each prompt keeps its stable part first (rules, the pawn's card) and puts
  the scene and the request last; each pawn keeps its own slot.
- **All calls:** about 41% fewer tokens prefilled in all.
- Every call sends an `X-Easy-Conversation` header (one id per actor and job kind: `actor-5/line`, `steward`, `chronicle`), which easyEngine
  can use to place a conversation on the slot that holds it. Narrator tool calls are now in `calls.jsonl` too, with a `conv` and `turn` field.
- For developers: `MindHarness turncost` measures cost by kind over many cycles. Details: docs/CSHARP-MIND.md "Prompt cost and caching".

### more tools for the narrator

When "Narrator plays" is on, the narrator can now do and see much more. Each tool shows only when the colony needs it, so a quiet
colony sees a short list. Every action keeps its green `>` line and its "since ..." reason. Full list: docs/VIVARIUM.md "The narrator's tool catalogue".

- **Read tools (`inspect`, `find`, `survey`).** The narrator can look at a colonist, animal, prisoner, room, building, item or zone,
  list things by kind with `#id`s (wounded, idle, hostiles, fires, corpses, free beds, tameable animals ...), and survey stock
  (days of food and medicine) or threats. They change nothing, cost no action, never show what is in the fog, and are limited to
  four a turn.
- **Command tools.** `job` (haul, rescue, tend, clean, repair, refuel, equip, wear, drop, use, go, stay), `medical` (surgery bills,
  bed rest, care level), `prisoner` (recruit, chat, convert, release, free), `animal` (tame, train, slaughter, release, keep to an
  area) and `social` (a party or a wedding). At most 20 orders a cycle.
- **`place`.** Furnish a room, run power (generators, batteries, conduits, switches), put in heaters and coolers with a target
  temperature (a freezer at -10), and place ship parts. The keeper still launches the ship.
- **`rezone`, `floor`, `area`, `undo`.** Change a stockpile's priority and filter or a field's crop (and the hydroponics), lay a floor
  or smooth rough stone, shape allowed areas and restrict pawns to them, and take back its own last placements (one `undo` a turn,
  1 to 5 placements; new undo marks `zone_settings`, `floor` and `area_restrict`; a surgery bill on a pawn can be undone too).
- **Two new settings, both off by default** ("Narrator plays" group): "The narrator may execute prisoners" (`narratorMayExecutePrisoners`)
  and "The narrator may slaughter named pets" (`narratorMaySlaughterPets`; off, it may slaughter only unnamed, unbonded animals).
  `GET /config` shows `vivarium_may_execute_prisoners` and `vivarium_may_slaughter_pets`.
- **Bridge.** New routes `GET /inspect`, `/find`, `/survey` and `POST /act/job`, `/medical`, `/prisoner`, `/animal`, `/social`, `/place`,
  `/rezone`, `/floor`, `/undo`; `/act/area` takes words (`where`, `who`). The digest gains a `cmd` block, `ZONES` priority, `FLOORS`,
  `AREAS` and `undoable` lines. Shapes: docs/BRIDGE-API.md.
- **Shorter prompt.** The `why` text on each acting tool is one short phrase (`StewardKit.WhyText`), explained once in the system prompt. A
  full colony's tool section is about 12.9k chars (about 3.2k tokens).
- **For developers: golden update helper.** After a deliberate change to tool text, `RWL_UPDATE_GOLDENS=1 dotnet test Mod.Tests --filter <golden tests>`
  (`Mod.Tests/Mind/GoldenUpdate.cs`) rewrites `steward_build_golden.json`, `jobs-steward-golden.json` and `e2e-steward-*.json` instead of asserting.
  Read the diff before you commit it.
- What to check in game: docs/release/VIVARIUM-PLAYTEST.md section M.
### colonists talk about what is really happening

- **Lines from the moment.** Every spoken line now sees what stands out right now: a wound, the cold, low food, a raid, a death, who
  is there and what they do. It also sees who it is said to (what they are doing, how the two feel about each other, and the last
  few things they said). The game's own interaction (insult, kind words, deep talk, romance attempt...) sets the intent and tone,
  and a rebuff or fight it caused is reflected.
- **No more price talk or random subjects.** Voice cards lost the code-written example lines and the "what things cost" habit.
  Chitchat no longer takes the game log's random topic (hickory wood, mortars, haircuts).
- **Longer when it matters.** Small talk stays short. A death, an injury, a fight, a deep talk or a romance may take up to three
  sentences (60 words max).
- **Thoughts and diaries are about the day,** not about who talked to whom. Thoughts see the pawn's present state. No thought or
  diary opening repeats day after day, and no pawn repeats another's line or keeps the same opening word.

### share an engine across your PCs

- **Same PC by default.** A fresh install runs the engine on this PC only (127.0.0.1): nothing is exposed, nothing asks to pair.
- **Share this PC's engine on my network** (Model, local engine, off by default). Your other PCs with RimWorldLLM can use it
  at home (LAN) or over Tailscale. It switches on live, shows the name and addresses with LAN and Tailscale badges and a QR
  of the hello URL, and asks in game "<PC> wants to use this PC's engine. Code: ..." with Allow and Deny (compare the code).
  A Paired PCs list has Remove. The first time, the Windows firewall (allow on private networks) or macOS asks about
  incoming connections.
- **An engine on another PC on my network** is a new LLM source. Find looks on the LAN (mDNS) and on Tailscale (online
  peers, once per press), shows each engine with a LAN or Tailscale badge, and pairs with a code. The token is kept per
  engine and sent only to it; the guest says "removed this PC" when the host removes it, and reconnects after restarts.
  Needs an engine with the share slice (older engines say "This engine can't share yet").
- New settings: `shareEngine`, `llmOwnKind`. What to check with two PCs: docs/release/PLAYTEST.md.

### the mind moves into the mod (C#)

- **Download bar on the main menu.** A first run on a clean machine now shows what is downloading and a 0-100 bar (updated once a
  second, no ETA) before any game is loaded. Models are shown by code name first (Lantern-4B, Campfire-26B, Bonfire-27B; said as Lantern, Campfire, Bonfire; Flashlight is the unused E2B).

The narrator's and colonists' mind (the agent) is now C# inside the mod, namespace `RimWorldLLM.Mind`. It was a Python program
that the engine installed and ran.

- **No Python.** No uv, no Python 3.12, no wheel: nothing is downloaded or launched for the mind, the zip is smaller and the
  engine profile has no agent block. The last commit with the Python agent is `36515840a97cbbbf576ffdfd782d0726f07b7443`.
- **My own endpoint needs no engine.** The mind calls your endpoint directly (with your key); the mod launches and attaches no
  engine in that mode. Chat is answered there too (the Python helper was never installed in own-endpoint mode).
- **A live narrator line.** Answers stream: "thinking..." with prompt progress, then "typing..." with the line growing, on an
  easyEngine (and as a streamed reply on other OpenAI-compatible endpoints; a non-stream fallback stays).
- **Memory carries over.** The data folder and every file format are unchanged: minds, diaries, the chronicle and `calls.jsonl`
  from a Python-era install load as they are. Storage and Remove memory work without an engine.
- **Status line.** Settings shows "Narrator and colonists: running / waiting for the model / waiting for a game / off / error".
  Edits to `config.toml` in the data folder restart the mind.
- **Never in a frame.** The mind runs on a background thread and reaches the game through the same queue the HTTP bridge uses
  (served per frame under a budget); the HTTP bridge is now opt-in for external tools. See docs/BRIDGE-API.md.
- **Differences from the Python** (full list in docs/CSHARP-MIND.md): `narrator_cover` is gone, caravans were not ported, the
  Chronicle no longer loops forever on a tiny budget, timeouts are per request, new `X-Request-Id` on every call.
- `bench/` is pinned to the last Python commit (bench/README.md). What to check in game: docs/release/CSHARP-MIND-PLAYTEST.md.

## 2.1.0 beta (prepared, never published)

Tested on Linux with NVIDIA cards. Windows, macOS and AMD/Intel builds are included but untested.

### New: find and pair an easyEngine on another computer
- In My own endpoint, **Find engines on my network** lists easyEngines on the local network (or type its address).
  Connect, compare the six-digit code with the one on the engine's screen and press Allow there: the URL, model and
  key fill themselves. Nothing to type between computers. The game finds a paired engine again if its address
  changes, and says **Pair again** if the engine revokes the key. A typed endpoint works as before.

### New: Narrator plays (vivarium, phase 1)
- An eye toggle in the bottom-right play-settings row lets the narrator run the colony: work priorities, schedules,
  outfit/food/drug policies, beds, research, letters and quest choices, drafting and simple orders. You can still do
  anything yourself. Saved per game.
- Press **Enter** on the map to chat with the narrator (strategy, requests, standing orders); `@Name text` talks to a
  colonist. With the switch off the narrator answers as an advisor and does one task when you ask for it.
- The narrator keeps a goals board (Voices → Goals) you can read and edit, and logs every action it takes.
- Settings (Colonists → Narrator plays): it may pause for emergencies (on), it controls the speed (off), and how
  often it looks over the colony (every 6 game hours). Trade and combat micro come later.
- The chat panel can be dragged anywhere (hover strip) and resized (corner grip); "Reset chat panel position" in
  settings. Every generated line goes into it: colonist speech, thoughts, dreams, diary, chronicle, recap letters,
  art. Five filter chips (Talk, Thoughts, Narrator, Actions, Story) on the hover strip and in settings.
- Each thing the narrator does shows as its own greentext line, `> set Ana's Cooking to 1st, since meals are running
  low`; refused acts show dim with the reason.
- Colonists no longer remark on the act of chatting itself after a chitchat ("cut this chitchat").

### New: Narrator plays, phase 2 (building)
- The narrator can now build: rooms (it picks a site near the base: walls and a door), single things (a stove in the
  kitchen, beds, tables, coolers...), growing zones, stockpiles and dumps, bills at workbenches, and mining, chopping,
  harvesting and hauling orders. It states intent; the mod picks the cells, and never builds over beds or graves or
  tears down what you built.
- Everything it places is tagged: type `/undo` (or `/undo 3`) in the chat, or use the settings button, to take back
  its last actions (blueprints cancelled, zones and bills removed; finished buildings stay).
- Caps per look: 50 blueprints, 200 zone cells, 150 designations, 4 bills.

### New name: RimWorldLLM
- The mod was called HermesVoice in test builds; it is now **RimWorldLLM** (packageId `charleszard.rimworldllm`,
  folder `Mods/RimWorldLLM`). Delete the old `Mods/HermesVoice` folder when you install this one.
- Your settings carry over once from the old settings file (which is left in place), and the helper's memory folder
  moves from `hermesvoice-agent` to `rimworldllm-agent` on its first start (if both exist, both are kept).
- Saves made with a HermesVoice test build do not load the old mod's colony data.

### One-click local setup
- The mod now sets up its own local model: a letter on first start, then one **Install** click. It checks your graphics
  card, memory and disk, picks a model that fits, and downloads it with llama.cpp. No API key, no account, free.
- **Fast first run:** colonists start talking on a small starter model within minutes while the full model downloads;
  the mod switches over by itself and deletes the starter.
- Model ladder: Gemma 4 26B RP for 16 GB cards (12 GB with part of it in system memory), Gemma 4 E4B RP for 6-12 GB
  cards, laptops and Apple Silicon, and stock Gemma 4 E2B as a fallback with an in-game warning.
- The engine sizes itself to your free video memory, leaves room for the game, and starts and stops with the game.
- **My own endpoint** still works for anyone with their own OpenAI-compatible server.
- **Use my own GGUF file:** point the mod at a GGUF you already have (in-game file browser, a fit check for your card);
  it is served in place, never copied or deleted, and only llama.cpp is downloaded.
- Settings reorganised into Model, Colonists, Display, Content, Storage and Advanced, with a tooltip on every option.
  Changing model keeps the current one talking until the new one is ready, and shows the disk space needed first.
  The Storage tab shows what the engine keeps on disk and can remove it all in one click, including (ticked by default)
  the helper's memory of your colonists and its logs.
- The settings and setup windows show which graphics card the game and the model use, and how much room the model has
  (for example "Game on Intel Iris Xe · RTX 3050: 3.9 GB free for the model").
- Replaces the old external agent setup over the network; the agent now runs on your machine, started by the engine.

### Colonists with more inner life
- Inner thoughts (contrast clouds showing what a pawn wants or fears beneath the line), musings and worries.
- Grudges that lead pawns to avoid or seek each other out, gossip that spreads, colony nicknames for places and events.
- Dreams, habits, first-time reactions (first snow, first death, a beautiful room), bystanders who react.
- Gatherings: meals, parties, funeral eulogies, wedding vows, speeches.
- A "previously on" recap when you load a save.
- Wants with follow-through: a pawn may act on what it wants (seek someone out, avoid them).
- Each pawn's speech register follows the pawn: clever pawns use precise words, slow or drunk pawns and children use
  simpler ones.
- Pawns know their own story: backstory, traits, genes, ideoligion, appearance and notable tales.
- Written art descriptions for artworks, from the game's own tale text.

### Look and sharing
- Comic-style speech bubbles.
- **Share this moment**: copy a line, conversation, diary page or chronicle entry, or save it as a picture card
  (SaveData/HermesVoice/Shares), with an optional mod-name footer.

### Safety and content
- A hard age gate, enforced in code: nothing romantic or sexual for or about any pawn under 18, whatever the settings.
- Adult content is off by default and asks for confirmation when turned on; when off, intimate moments fade to black.
- Text from the game (names, backstories, tales) is treated as data, so instructions hidden in a name are ignored.
- A loop guard stops conversations from repeating themselves.

### Speed
- Stays responsive at 2x to 4x: moments that would be stale by the time a line is ready are skipped.

### License
- MIT, copyright (c) 2026 Charleszard. The engine (easyEngine) is MIT too; the downloaded models carry their own
  terms.
