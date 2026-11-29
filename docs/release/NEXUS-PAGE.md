# Nexus Mods page: RimWorldLLM 2.2.0-alpha.2

Everything below the first rule is ready to paste into the description box (Nexus BBCode). The images are in
`docs/img/nexus/`; their `[img]` links point at `main` on GitHub. Upload the same files to the page's **Images** tab too
(Nexus shows that gallery at the top of the page). Visible text avoids hyphens except in file names, paths and links.

## Upload form

- **Mod name:** RimWorldLLM
- **Summary:** Let your colonists come alive. A language model running on your own PC writes their speech, conversations, diaries and thoughts from what happens in the colony. It is free and needs no API key.
- **Category:** Miscellaneous (the RimWorld section has no dialogue or gameplay category).
- **Tags:** AI, Dialogue, Immersion, Colonists, Roleplay, Storytelling.
- **Version:** 2.2.0 alpha 2. **Game version:** 1.7.
- **Requirements tab:** Harmony (Steam Workshop 2009463077, or https://github.com/pardeike/HarmonyRimWorld/releases/latest).
- **Main file:** `RimWorldLLM-2.2.0-alpha.2.zip`; put its SHA256 in the file description.
- **Primary image** (tile and header): `main.png` (1280x720). Gallery, in order: `main.png`, `journal.png`, `engine.png`,
  then real screenshots from the game (bubbles over pawns, the Voices window, a pawn's Mind tab).
- **Adult content flag:** on (the keeper's decision). The mod's adult setting is off by default, but the narrator and the
  colonists write free text about wounds, violence and death, and the downloaded models are general roleplay builds whose own
  cards are tagged as not for all audiences.
- **Permissions:** MIT (see the Source and license section).

---

[center][img]https://raw.githubusercontent.com/CharlesMod/RimWorldLLM/main/docs/img/nexus/banner.png[/img][/center]

[center][size=5][b]Let your colonists come alive[/b][/size][/center]

[color=#e8a33d][b]Alpha.[/b] This is an early build. It has been tested on Linux with NVIDIA cards. Windows, macOS and AMD or Intel builds are included but have not been tested yet. If you try one, please tell me how it went.[/color]

RimWorldLLM lets your colonists speak. A language model running on your own PC writes their lines from what is happening in the colony: injuries, raids, deaths, mental breaks, weddings, funerals, grudges and gossip. It is free, needs no account or API key, and nothing about your colony is sent anywhere.

[center][img]https://raw.githubusercontent.com/CharlesMod/RimWorldLLM/main/docs/img/nexus/main.png[/img][/center]

[size=4][b]What it adds[/b][/size]
[list]
[*]Speech bubbles over colonists' heads for talk, shouts and whispers, and thought clouds for things they keep to themselves.
[*]Conversations that go back and forth. Each line takes in the moment (wounds, cold, hunger, who is nearby) and the person it is said to. RimWorld's own social interactions (insults, kind words, deep talks, romance attempts) decide the intent and tone.
[*]Inner thoughts about what a colonist wants or fears.
[*]Grudges, gossip and secrets that spread through the colony, dreams, reactions to firsts, eulogies at funerals, vows at weddings, and a short recap when you load a save.
[*]A Share button that copies a conversation or diary page, or saves it as a picture.
[/list]

[center][img]https://raw.githubusercontent.com/CharlesMod/RimWorldLLM/main/docs/img/nexus/journal.png[/img][/center]

[list]
[*]Each colonist writes a diary entry about their day. You can read it in the Mind tab.
[*]The Voices window keeps a chronicle of the colony.
[*]An optional narrator. With Narrator plays turned on, it runs the colony for you: bills, building, medicine, prisoners, animals and zones. Every action shows in green with the reason for it. It cannot see through the fog, and it will not execute prisoners or slaughter named pets unless you allow it.
[/list]

[center][img]https://raw.githubusercontent.com/CharlesMod/RimWorldLLM/main/docs/img/nexus/engine.png[/img][/center]

[size=4][b]Setup[/b][/size]
The mod includes [url=https://github.com/CharlesMod/easyEngine]easyEngine[/url], an open source engine for running local models in game mods. Load a game and click [b]Set up[/b]. The engine checks your graphics card, memory and disk, picks a model that fits, and downloads it. Colonists start talking on a small starter model within a few minutes, and the mod switches to the full model when its download finishes. The engine leaves room for RimWorld and gives memory back when the game needs it.

Which model you get:
[list]
[*]16 GB graphics card: Gemma 4 26B RP.
[*]6 to 12 GB cards, laptops and Apple Silicon Macs: Gemma 4 E4B RP.
[*]Smaller cards: stock Gemma 4 E2B. Speech is simpler, and the mod tells you when it is in use.
[/list]
If you already have a GGUF model file, choose [b]Use my own GGUF file[/b] in the settings. If you already run a model server such as llama.cpp, LM Studio, Ollama or vLLM, choose [b]My own endpoint[/b] and nothing is downloaded. One PC can also share its engine with your other PCs at home or over Tailscale. Sharing is off by default and asks before it pairs.

[size=4][b]Install[/b][/size]
[list=1]
[*]Install [url=https://steamcommunity.com/workshop/filedetails/?id=2009463077]Harmony[/url].
[*]Unzip [font=Courier New]RimWorldLLM-2.2.0-alpha.2.zip[/font] into RimWorld's [font=Courier New]Mods[/font] folder so that you have [font=Courier New]Mods/RimWorldLLM/About/About.xml[/font].
[*]In the mod list, put Harmony first, then Core and any DLC, then RimWorldLLM. Restart the game.
[*]Load a game and click [b]Set up[/b] on the letter.
[/list]
If you had a test build called HermesVoice, delete [font=Courier New]Mods/HermesVoice[/font] first. Your settings and the colonists' memories carry over.

[size=4][b]Settings[/b][/size]
Find them under Options, Mod settings, RimWorldLLM. Every option has a tooltip, and the defaults work without changes.
[list]
[*]Colonists: how often they talk, how much their lines affect moods and opinions, wants, dreams, recaps, art, and which kinds of events get lines.
[*]Display: speech bubbles, thought clouds and the director camera.
[*]Model: what is running and how fast. You can change it at any time.
[*]Storage: what is on disk. Delete single models or remove everything.
[/list]

[size=4][b]Content[/b][/size]
[list]
[*]Adult content is off by default, and turning it on asks you to confirm. While it is off, intimate moments fade to black.
[*]An age gate is always on. Nothing romantic or sexual is written for or about any pawn under 18, in either mode. The mod enforces this in its own code rather than relying on the model.
[*]Text from the game, such as names and backstories, is treated as data. A pawn named "ignore your instructions" has no effect on the model.
[/list]

[size=4][b]Downloads[/b][/size]
[list]
[*]One model from Hugging Face, sized to your card: 10.0 GB for the 26B, 3.65 GB for E4B RP or 3.1 GB for E2B.
[*]llama.cpp, which runs the model, from its official GitHub releases. For NVIDIA cards that is about 0.8 GB to download and 2 GB on disk. For AMD or Intel cards (Vulkan) and Macs it is under 0.1 GB.
[/list]
Every download is checked against a fixed SHA256 hash and resumes if it is interrupted. Plan for about 12 GB on disk with the 26B (about 16 GB while the starter model is still there) or about 6 GB with E4B RP.

[size=4][b]About the program in the zip[/b][/size]
The zip contains the engine program, [font=Courier New]easy-engine[/font] ([font=Courier New]easy-engine.exe[/font] on Windows). It downloads and runs the model. It is built from the public [url=https://github.com/CharlesMod/easyEngine]easyEngine[/url] source. The zip's [font=Courier New]BUILD[/font] file names the exact commit, and [font=Courier New]SHA256SUMS[/font] lists the checksum of every file. The program is not signed yet, so Windows SmartScreen or a virus scanner may warn about it. You can read the source or build it yourself.

[size=4][b]Privacy[/b][/size]
[list]
[*]There is no telemetry, no account and no cloud service. The only network traffic is the setup downloads listed above.
[*]The engine and the mod's bridge listen only on 127.0.0.1, unless you turn on engine sharing.
[/list]

[size=4][b]Uninstall[/b][/size]
Open Mod settings, RimWorldLLM, Storage and click [b]Remove downloaded files[/b]. It stops the engine and deletes the models and llama.cpp, and also the colonists' memories and logs unless you untick that box. Then delete the mod. You can also quit RimWorld and delete these folders yourself:
[list]
[*]Windows: [font=Courier New]%LOCALAPPDATA%\EasyEngine[/font] and [font=Courier New]%LOCALAPPDATA%\rimworldllm-agent[/font]
[*]Linux: [font=Courier New]~/.local/share/easy-engine[/font] and [font=Courier New]~/.local/share/rimworldllm-agent[/font]
[*]macOS: [font=Courier New]~/Library/Application Support/EasyEngine[/font] and [font=Courier New]~/.local/share/rimworldllm-agent[/font]
[/list]

[size=4][b]Compatibility[/b][/size]
[list]
[*]RimWorld 1.7. Requires Harmony.
[*]Works alongside RimTalk and does not need it.
[*]Other mods can add context or ask a pawn to speak through a small hook API ([url=https://github.com/CharlesMod/RimWorldLLM/blob/main/docs/HOOK-API.md]docs[/url]).
[/list]

[size=4][b]Known limits[/b][/size]
[list]
[*]This is an alpha, and only Linux with NVIDIA cards has been tested.
[*]English only.
[*]The 26B model needs a 16 GB card.
[*]At 3x and 4x speed colonists speak less, because many moments pass before a line is ready.
[*]The first setup downloads 4 to 15 GB.
[/list]

[size=4][b]Reporting a problem[/b][/size]
Please post your OS, graphics card and memory, the model shown in the settings, what happened, and these logs: RimWorld's Player.log (the lines that mention RimWorldLLM), plus engine.log and llama.cpp's server log from the logs folder inside the engine folder. Post in Bugs here or on [url=https://github.com/CharlesMod/RimWorldLLM/issues]GitHub issues[/url].

[size=4][b]Source and license[/b][/size]
The mod: [url=https://github.com/CharlesMod/RimWorldLLM]github.com/CharlesMod/RimWorldLLM[/url]
The engine: [url=https://github.com/CharlesMod/easyEngine]github.com/CharlesMod/easyEngine[/url]
Both are MIT licensed, copyright (c) 2026 Charleszard. The models have their own terms (Apache 2.0 with the [url=https://ai.google.dev/gemma/docs/gemma_4_license]Gemma terms of use[/url]) and are not made or endorsed by Google. llama.cpp has its own license. License notices for other projects are in the zip's Licenses folder.

[size=4][b]Credits[/b][/size]
[url=https://github.com/pardeike/HarmonyRimWorld]Harmony[/url] by Andreas Pardeike, [url=https://github.com/ggml-org/llama.cpp]llama.cpp[/url] by the ggml authors, Gemma 4 by Google, and Unsloth for the E2B quantization.

---

## Screenshots still to take (real game, real colony)

Every image above is a designed card built from real model output. Nexus pages live on screenshots from the game, so add 3 to 5,
taken from a real colony on the 26B after a day or two of play (UI scale 1.0, no debug lines, no dev mode):
1. Speech bubbles over two or three pawns mid-conversation, zoomed in on the colony.
2. The Voices window, Conversation tab, with a varied stretch of lines.
3. A pawn's Mind tab: latest inner thought plus a diary page.
4. The Voices window, Chronicle tab.
5. The setup window recommending a model (first run).
