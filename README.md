# RimWorldLLM

Let your colonists come alive. A mod for [RimWorld](https://rimworld.com/) 1.7.

RimWorldLLM lets your colonists speak. A language model running on your own PC writes speech bubbles,
conversations, diaries, a colony chronicle and inner thoughts from what is happening in the colony:
injuries, deaths, raids, mental breaks, weddings, funerals, grudges and gossip. An optional narrator
can comment on the colony or play it for you.

It is free, needs no account or API key, and nothing about your colony is sent anywhere.

**Version 2.2.0 alpha 1.** It has been tested on Linux with NVIDIA cards. Windows, macOS and AMD or Intel
builds are included but have not been tested yet. Reports are welcome (see [Reporting a problem](#reporting-a-problem)).

## Install

1. Install [Harmony](https://steamcommunity.com/workshop/filedetails/?id=2009463077)
   from the Steam Workshop or [GitHub](https://github.com/pardeike/HarmonyRimWorld/releases/latest).
2. Install RimWorldLLM from Nexus Mods, or download the zip from the
   [GitHub releases](https://github.com/CharlesMod/RimWorldLLM/releases) and unzip it into
   RimWorld's `Mods` folder so that you have `Mods/RimWorldLLM/About/About.xml`.
   If you had a build called HermesVoice, delete the old `Mods/HermesVoice` folder first. Your settings and the
   colonists' memories carry over.
3. In the mod list, enable Harmony and then RimWorldLLM below it. Restart the game.

## First run

1. Start or load a game. A letter offers to set up a local model. Click **Set up**.
   If you closed it, go to Options, Mod settings, RimWorldLLM, Model, **Change model...**
2. The setup window shows your graphics card, memory and disk, and recommends a model.
   Click **Install**.
3. Colonists start talking within a few minutes on a small starter model while the
   full model downloads. Their speech is simpler until then, and the settings show the download.
4. When the full model is ready, the mod switches to it at a quiet moment, tells you,
   and deletes the starter to free the space.

The engine starts with the game and stops when you quit or when the game crashes.

## Hardware

| Your graphics card | Model you get | Notes |
|---|---|---|
| 16 GB or more | Gemma 4 26B RP (10.0 GB download) | Uses about 12 GB of video memory. |
| 12 GB | the 26B with part of it in system memory, or E4B RP | The 26B is slower here. |
| 6 to 12 GB, laptops, Apple Silicon | Gemma 4 E4B RP (3.65 GB download) | Good speech, plainer thoughts and art descriptions. Uses about 5 GB. |
| Very small card, or none | stock Gemma 4 E2B (3.1 GB download) | Speech is simpler and repeats more. The mod tells you when it is in use. |

The engine measures your free video memory and leaves room for the game. You can change the
model at any time in the setup window. On an RTX 5080 the 26B writes about 105 tokens per second
per conversation. On an older Tesla P40, E4B RP writes a line in about 1.4 seconds.

### What is downloaded

| What | From | Size |
|---|---|---|
| One model, sized to your card | Hugging Face | 3.1 to 10.0 GB |
| llama.cpp, which runs the model | its official GitHub releases (build b12680) | NVIDIA: about 0.8 GB to download, 2 GB on disk. AMD or Intel (Vulkan) and Macs: under 0.1 GB |

Every download is checked against a fixed SHA256 hash and resumes if it is interrupted. With an NVIDIA
card, plan for about 12 GB on disk with the 26B (about 16 GB while the starter model is still
there) or about 6 GB with E4B RP.

### Already have a GGUF model file?

Go to Options, Mod settings, RimWorldLLM, Model, **Use my own GGUF file...** Pick the file with
**Browse...**, click **Check** to see whether it fits your card, then click **Use this file**. The file
stays where it is and is never copied or deleted. Only llama.cpp is downloaded.

### Already run a model server?

Go to Options, Mod settings, RimWorldLLM, Model, choose **My own endpoint** and enter the URL of
any OpenAI compatible server (llama.cpp, LM Studio, Ollama, vLLM and others). Nothing is downloaded.

## Settings

Find them under Options, Mod settings, RimWorldLLM. Every option has a tooltip, and the defaults work without changes.

- **Model:** what is running and how fast, and **Change model...**, which lists each model with its size,
  memory need and whether it fits your machine. Switching keeps the current model talking until the new one
  is ready, then offers to delete the old one. You can also pick **Use my own GGUF file...** or **My own endpoint**.
- **Colonists:** how often they talk, how much their lines affect moods and opinions, wants, dreams, recaps, art,
  and which kinds of events get lines.
- **Display:** speech bubbles, thought clouds and the director camera.
- **Content:** adult content, which is off by default. The age gate is always on.
- **Storage:** where the engine keeps its files and how much space they take, **Open folder**, deleting single
  models, and **Remove downloaded files...** to free all of it.
- **Advanced:** bridge port, address and token, and debug tools. You only need these for development.

The full list with defaults is in [the settings reference](docs/SETTINGS.md).

## Content settings

- **Adult content** is off by default, and turning it on asks you to confirm. While it is off,
  intimate moments fade to black.
- **The age gate is always on.** Nothing romantic or sexual is written for or about any pawn under 18, in
  either mode. The mod enforces this in its own code rather than relying on the model.
- Text from the game, such as names, backstories and tales, is treated as data. A pawn named
  "ignore your instructions" has no effect on the model.
- Each kind of moment (injuries, deaths, raids, art, sleep, gatherings and more) has its own switch
  in the settings, as do written art descriptions and the footer on shared pictures.

## Sharing a moment

Log lines, conversations, diary pages and chronicle entries have a **Share** button. It copies the
text or saves a picture to `SaveData/RimWorldLLM/Shares` in RimWorld's save data folder.

## Privacy

- Everything runs on your machine. There is no telemetry, no account and no cloud service.
- The only network traffic is the setup downloads listed above, from Hugging Face and GitHub.
- The engine and the mod's bridge listen only on `127.0.0.1`.
- The mod keeps the colonists' memories and a log of model calls on your disk (see below).

## Uninstall

Go to Options, Mod settings, RimWorldLLM, Storage, **Remove downloaded files...** It stops the engine,
deletes the models and llama.cpp, and also deletes the colonists' memories and logs unless you untick
that box. The engine keeps only its small log and state files. Your own GGUF file is never touched.
Then unsubscribe from the mod or delete `Mods/RimWorldLLM`.

To do it by hand, quit RimWorld (the engine stops with it) and delete:

- the engine folder:
  - Windows: `%LOCALAPPDATA%\EasyEngine`
  - Linux: `~/.local/share/easy-engine`
  - macOS: `~/Library/Application Support/EasyEngine`
- the folder with the colonists' memories and logs:
  - Windows: `%LOCALAPPDATA%\rimworldllm-agent`
  - Linux and macOS: `~/.local/share/rimworldllm-agent` (or under `$XDG_DATA_HOME` if you set it)
- if you like, the `RimWorldLLM` folders in RimWorld's `Config` folder (settings) and in `SaveData` (shared pictures).

To free some space, delete models you no longer use in Settings, Storage.

## Troubleshooting

| Problem | Try |
|---|---|
| No setup letter | Options, Mod settings, RimWorldLLM, Model, **Change model...** |
| The download stopped | Open the setup window and click **Retry**. It resumes where it left off. |
| "Not enough space" | The starter keeps working. Free some disk space and the download resumes by itself. |
| Colonists are quiet | Check the status line in Settings, Model. At 3x and 4x speed many moments pass before a line can be written. |
| Speech is simple or repeats | You are on the starter (wait for the download) or on E2B (see Hardware). |
| The game stutters or runs out of video memory | The engine shrinks when the game needs memory. If it keeps happening, choose a smaller model. |
| A virus scanner warns about the engine program | It ships with the mod and is built from the public [easyEngine](https://github.com/CharlesMod/easyEngine) source. The zip's `SHA256SUMS` file lists the checksums. |
| It says the engine does not answer | The setup window shows the engine's log. Logs are in the `logs` folder inside the engine folder. |

### Reporting a problem

Please include your OS, graphics card and its memory, the model shown in the settings, what you
expected and what happened, and these logs:

- RimWorld's `Player.log` (the lines with `[RimWorldLLM]`):
  Windows `%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Player.log`,
  Linux `~/.config/unity3d/Ludeon Studios/RimWorld by Ludeon Studios/Player.log`,
  macOS `~/Library/Logs/Ludeon Studios/RimWorld by Ludeon Studios/Player.log`.
- the engine, llama.cpp and agent logs from the `logs` folder inside the engine folder.

Post it on [GitHub issues](https://github.com/CharlesMod/RimWorldLLM/issues) or the Nexus
Mods page. The logs contain no account data, but they do contain your colonists' names and lines.

## Known limits

- This is an alpha. Only Linux with NVIDIA cards has been tested. Windows, macOS and AMD or Intel have not.
- English only. The 26B in particular is weaker in other languages.
- The 26B needs a 16 GB card. Most people will get E4B RP, which is good but plainer.
- At 3x and 4x speed colonists speak less, because many moments pass before a line is ready.
- The first setup downloads about 4 to 15 GB, depending on the card.
- RimWorld 1.7 only.

## Compatibility

- Requires Harmony.
- Works alongside RimTalk and does not need it.
- Other mods can add context or ask a pawn to speak through a small [hook API](docs/HOOK-API.md).

## For developers

- [Developing](docs/DEVELOPING.md): how the mod works, building it, the event list, the repository
  layout, and running an outside agent over the HTTP bridge.
- [Bridge API](docs/BRIDGE-API.md): the bridge protocol and RimWorld schema.
- [Hook API](docs/HOOK-API.md): the API for other mods.
- [Engine](docs/ENGINE.md): the local engine on the RimWorld side. The engine itself is
  [easyEngine](https://github.com/CharlesMod/easyEngine).
- [Spec](docs/SPEC.md), [speed](docs/SPEED.md), [model bench](docs/MODEL-BENCH.md),
  [E4B pass](docs/E4B-PASS.md) and [creative round](docs/CREATIVE-ROUND.md): design, speed and quality measurements.
- [The mind](docs/CSHARP-MIND.md): the agent, which runs inside the mod as C# (`Mod/Source/Mind`).
- Releases: `scripts/package-release.sh` and [the release notes folder](docs/release/).

## License

MIT, copyright (c) 2026 Charleszard. See [LICENSE](LICENSE). The engine,
[easyEngine](https://github.com/CharlesMod/easyEngine), is MIT too. The downloaded models have
their own terms (Apache 2.0 with the [Gemma terms of use](https://ai.google.dev/gemma/docs/gemma_4_license))
and are not made or endorsed by Google. llama.cpp has its own license.
