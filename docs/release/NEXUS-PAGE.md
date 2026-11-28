# Nexus Mods page: RimWorldLLM 2.2.0 beta

Everything below the first rule is ready to paste into the description box (Nexus BBCode). The images are in
`docs/img/nexus/`; their `[img]` links point at `main` on GitHub, so they show once this branch is merged and pushed.
Upload the same files to the page's **Images** tab too (Nexus shows that gallery at the top of the page).

## Upload form

- **Mod name:** RimWorldLLM: Local AI Colonist Dialogue (one click, no API key)
- **Summary** (255 characters max; this one is 209): Colonists talk in their own voices: speech bubbles, conversations, diaries, inner thoughts, a colony chronicle. Runs entirely on your PC: free, no API key, one-click setup picks a model for your graphics card.
- **Category:** Gameplay (or a dialogue/immersion category if the RimWorld section has one).
- **Tags:** AI, Dialogue, Immersion, Colonists, Roleplay, Storytelling, Quality of Life.
- **Version:** 2.2.0 beta. **Game version:** 1.7.
- **Requirements tab:** Harmony (Steam Workshop 2009463077, or https://github.com/pardeike/HarmonyRimWorld/releases/latest).
- **Main file:** `RimWorldLLM-2.2.0-beta.zip`; put its SHA-256 in the file description.
- **Primary image** (tile and header): `main.png` (1280x720, 16:9). Gallery, in order: `main.png`, `journal.png`,
  `engine.png`, then real in-game screenshots (bubbles over pawns, the Voices window, a pawn's Mind tab).
- **Adult content flag:** keeper decision. The mod's adult setting is off by default; the downloaded models are general
  roleplay builds whose own cards are tagged not-for-all-audiences.
- **Permissions:** MIT (see the Source and license section).

---

[center][img]https://raw.githubusercontent.com/CharlesMod/RimWorldLLM/main/docs/img/nexus/banner.png[/img][/center]

[center][size=5][b]Your colonists talk. In their own voices, on your own PC.[/b][/size]
[size=3]Free  ·  No API key  ·  No account  ·  One click to set up  ·  Nothing leaves your machine[/size][/center]

[color=#e8a33d][b]Beta.[/b] Tested on Linux with NVIDIA cards. Windows, macOS and AMD/Intel builds are included but not yet tested. If you try one, please tell us how it went.[/color]

RimWorldLLM gives every colonist a mind and a way of speaking. They talk about what is actually happening in your colony: the wound that still stings, the raid last night, the friend at the funeral, the cook who keeps ruining the stew. The tone matches RimWorld's own: dry, grounded, sometimes grim.

[size=4][b]What it adds[/b][/size]

[center][img]https://raw.githubusercontent.com/CharlesMod/RimWorldLLM/main/docs/img/nexus/main.png[/img][/center]

[list]
[*][b]Speech bubbles[/b] over their heads, in comic-style balloons: talk, shouts, whispers, and thought clouds over a pawn who keeps something to themselves.
[*][b]Real conversations[/b] that go back and forth. Each line sees the moment (injuries, cold, hunger, a raid, a death, who is there and what they are doing) and who it is said to. The game's own interactions (insults, kind words, deep talks, romance attempts) set the intent and tone.
[*][b]Inner thoughts[/b]: what a pawn wants or fears but does not say.
[*][b]Grudges, gossip and secrets[/b] that travel through the colony, plus dreams, first-time reactions, eulogies at funerals, vows at weddings, and a "previously on" recap when you load a save.
[*][b]Share a moment:[/b] copy a conversation or diary page, or save it as a picture card.
[/list]

[center][img]https://raw.githubusercontent.com/CharlesMod/RimWorldLLM/main/docs/img/nexus/journal.png[/img][/center]

[list]
[*][b]Diaries:[/b] every colonist writes about their day, in the Mind tab.
[*][b]The colony chronicle:[/b] a running history of your colony, in the Voices window.
[*][b]A narrator (optional):[/b] comments on your colony, or, with "Narrator plays" on, helps run it: bills, building, medicine, prisoners, animals, zones and more, each action marked with a green [b]>[/b] line and a reason. It never sees through the fog, and it can never execute prisoners or slaughter named pets unless you allow it.
[/list]

[size=4][b]Powered by easyEngine: one click, then it just runs[/b][/size]

[center][img]https://raw.githubusercontent.com/CharlesMod/RimWorldLLM/main/docs/img/nexus/engine.png[/img][/center]

The mod ships with [url=https://github.com/CharlesMod/easyEngine]easyEngine[/url], an open-source local AI engine built for game mods. On first start the mod offers to set it up: click [b]Set up[/b], then [b]Install[/b]. From there it handles everything:
[list]
[*][b]Sizes itself to your PC.[/b] It reads your graphics card, memory and disk, and recommends the model that fits.
[*][b]Talking in minutes.[/b] Colonists speak on a small starter model while the full one downloads; then it swaps the full model in at a quiet moment and deletes the starter.
[*][b]Shares the GPU with the game.[/b] It measures free video memory, leaves room for RimWorld, shrinks when the game needs memory and grows back when it is idle.
[*][b]Verified downloads.[/b] A pinned llama.cpp build and the model, SHA-256 checked, resumable if interrupted.
[*][b]Lives and dies with the game.[/b] It starts when you play and stops when you quit, even after a crash.
[/list]
[b]Which model you get:[/b] 16 GB card: Gemma 4 26B RP, the full experience. 12 GB: the 26B partly in system memory, or E4B RP. 6 to 12 GB, laptops, Apple Silicon: Gemma 4 E4B RP. Smaller cards: stock Gemma 4 E2B, simpler speech, and the mod tells you when it is in use.

Already have a GGUF model? [b]Use my own GGUF file[/b] in the settings. Already run a model server (llama.cpp, LM Studio, Ollama, vLLM)? Choose [b]My own endpoint[/b] and nothing is downloaded. Have a gaming PC and a laptop? One PC can [b]share its engine[/b] with your others at home or over Tailscale (off by default, asks before pairing).

[size=4][b]Install[/b][/size]
[list=1]
[*]Install [url=https://steamcommunity.com/workshop/filedetails/?id=2009463077]Harmony[/url].
[*]Unzip [font=Courier New]RimWorldLLM-2.2.0-beta.zip[/font] into RimWorld's [font=Courier New]Mods[/font] folder, so you get [font=Courier New]Mods/RimWorldLLM/About/About.xml[/font].
[*]In the mod list: Harmony, then Core and any DLC, then RimWorldLLM. Restart.
[*]Load a game and click [b]Set up[/b] on the letter.
[/list]
Had a test build called HermesVoice? Delete [font=Courier New]Mods/HermesVoice[/font] first; your settings and the colonists' memories carry over.

[size=4][b]Settings[/b][/size]
Options, Mod settings, RimWorldLLM. Every option has a tooltip; nothing needs changing to get started.
[list]
[*][b]Colonists:[/b] how often they talk, how much lines nudge moods and opinions, wants, dreams, recaps, art, and which kinds of events get lines (each has its own toggle).
[*][b]Display:[/b] speech bubbles, thought clouds, the director camera.
[*][b]Model:[/b] what is running and how fast; change it any time.
[*][b]Storage:[/b] what is on disk, delete single models, or remove everything.
[/list]

[size=4][b]Content[/b][/size]
[list]
[*][b]Adult content is off by default.[/b] Turning it on asks you to confirm. When it is off, intimate moments fade to black.
[*][b]A hard age gate is always on:[/b] nothing romantic or sexual for or about any pawn under 18, in either mode. It is enforced in code, not only asked of the model.
[*]Text from the game (names, backstories) is treated as data, so a pawn named "ignore your instructions" is just a strange name.
[/list]

[size=4][b]What is downloaded, and from where[/b][/size]
[list]
[*][b]One model[/b], sized to your card, from [b]Hugging Face[/b]: cmod/gemma4-rp-maxxed-GGUF (10.0 GB), cmod/gemma4-e4b-rp-GGUF (3.65 GB) or unsloth/gemma-4-E2B-it-GGUF (3.1 GB).
[*][b]llama.cpp[/b], which runs the model, from its [b]official GitHub releases[/b] (ggml-org/llama.cpp). NVIDIA (CUDA): about 0.8 GB download, 2 GB on disk. AMD/Intel (Vulkan) or Mac: under 0.1 GB.
[/list]
Every download is checked against a fixed SHA-256 and resumes if interrupted. Expect about 12 GB on disk for the 26B (about 16 GB at the peak while the starter is still there), or about 6 GB for E4B RP.

[size=4][b]About the executable in this mod[/b][/size]
The zip contains a small program, [b]easy-engine[/b], that downloads and runs the model ([font=Courier New]easy-engine.exe[/font] on Windows). It is built from the public [url=https://github.com/CharlesMod/easyEngine]easyEngine[/url] source; the zip's [font=Courier New]BUILD[/font] file names the exact commit and [font=Courier New]SHA256SUMS[/font] lists every file's checksum. It is not code-signed yet, so Windows SmartScreen or a virus scanner may warn about it: it is a new, unsigned program that downloads files, not one that does anything hidden. You can read or build it yourself.

[size=4][b]Privacy[/b][/size]
[list]
[*]No telemetry, no accounts, no cloud. The only network traffic is the setup downloads above.
[*]The engine and the mod's bridge listen on 127.0.0.1 only (unless you turn on engine sharing).
[/list]

[size=4][b]Uninstall[/b][/size]
Mod settings, RimWorldLLM, Storage, [b]Remove downloaded files[/b]: it stops the engine and deletes the models, llama.cpp and (box ticked by default) the colonists' memories and logs. Then delete the mod. Or quit RimWorld and delete these folders by hand:
[list]
[*]Windows: [font=Courier New]%LOCALAPPDATA%\EasyEngine[/font] and [font=Courier New]%LOCALAPPDATA%\rimworldllm-agent[/font]
[*]Linux: [font=Courier New]~/.local/share/easy-engine[/font] and [font=Courier New]~/.local/share/rimworldllm-agent[/font]
[*]macOS: [font=Courier New]~/Library/Application Support/EasyEngine[/font] and [font=Courier New]~/.local/share/rimworldllm-agent[/font]
[/list]

[size=4][b]Compatibility[/b][/size]
[list]
[*]RimWorld 1.7. Requires Harmony.
[*]Does not need RimTalk, and is meant to run alongside it.
[*]Other mods can add context or ask a pawn to speak through a small hook API ([url=https://github.com/CharlesMod/RimWorldLLM/blob/main/docs/HOOK-API.md]docs[/url]).
[/list]

[size=4][b]Known limits[/b][/size]
[list]
[*]Beta: only Linux with NVIDIA cards has been tested.
[*]English only.
[*]The best experience needs a 16 GB card.
[*]At 3x and 4x speed colonists speak less: many moments pass before a line can be written.
[*]The first setup is a large download (about 4 to 15 GB).
[/list]

[size=4][b]Reporting a problem[/b][/size]
Post your OS, graphics card and memory, the model shown in the settings, what happened, and the logs: RimWorld's Player.log (lines mentioning RimWorldLLM), and engine.log and llama-server.log from the engine folder's [font=Courier New]logs[/font] subfolder. Here in Bugs, or on [url=https://github.com/CharlesMod/RimWorldLLM/issues]GitHub issues[/url].

[size=4][b]Source and license[/b][/size]
Mod: [url=https://github.com/CharlesMod/RimWorldLLM]github.com/CharlesMod/RimWorldLLM[/url]  ·  Engine: [url=https://github.com/CharlesMod/easyEngine]github.com/CharlesMod/easyEngine[/url]
The mod and the engine are MIT licensed, copyright (c) 2026 Charleszard. The models carry their own terms (Apache 2.0 with the [url=https://ai.google.dev/gemma/docs/gemma_4_license]Gemma terms of use[/url]; not made or endorsed by Google), and llama.cpp has its own license. Third-party notices are in the zip's Licenses folder.

[size=4][b]Credits[/b][/size]
[url=https://github.com/pardeike/HarmonyRimWorld]Harmony[/url] by Andreas Pardeike  ·  [url=https://github.com/ggml-org/llama.cpp]llama.cpp[/url] by ggml-org  ·  Gemma 4 by Google  ·  Unsloth for the E2B quantization.

---

## Screenshots still to take (real game, real colony)

Every image above is a designed card built from real model output. Nexus pages live on in-game screenshots, so add 3 to 5,
taken from a real colony on the 26B after a day or two of play (UI scale 1.0, no debug lines, no dev mode):
1. Speech bubbles over two or three pawns mid-conversation, zoomed in on the colony.
2. The Voices window, Conversation tab, with a varied stretch of lines.
3. A pawn's Mind tab: latest inner thought plus a diary page.
4. The Voices window, Chronicle tab.
5. The setup window recommending a model (first run).
