# SHIFT//REMOTE

A remote-hacking puzzle game made for [GitHub Game Off 2026](https://itch.io/jam/game-off-2026) (theme: **SHIFT**).

**Play in the browser:** _(itch.io link — added at submission)_

You are MUTE, an underground hacker who works jobs through a remote camera program. Your partner DASH walks through the building on their own. You can't move DASH — you can only bend the building around them. Hold **Shift** to turn a room into a blueprint, then push rooms, open doors, switch off cameras and lasers, or skip a machine ahead on its beat. Every second of the connection raises your **TRACE**.

- **Engine:** Unity 6 (6000.6.0f1), custom pixel renderer, Web (WebGL2) build
- **Team:** solo — ReaHRineu
- **Content:** 11 requests in 3 chapters (Chapter 0 tutorial, Chapter 1 Old Town, Chapter 2 Factory), English / 한국어

## 한국어 요약

GitHub Game Off 2026(주제 SHIFT) 참가작입니다. 플레이어는 원격 카메라 프로그램으로 의뢰를 수행하는 뒷세계 해커 MUTE입니다. 조력자 DASH는 스스로 걸어가고, 플레이어는 DASH를 직접 움직이지 않고 건물을 바꿉니다. **Shift**를 누르면 조준한 방이 설계도가 되어 방을 밀거나, 문·카메라·레이저 상태를 바꾸거나, 기계의 박자를 앞당길 수 있습니다. 대신 접속해 있는 동안 **추적도(TRACE)**가 오르고, 100이 되면 들킵니다. 키보드로만 조작하며 영어·한국어를 지원합니다.

## How to play

Keyboard only. If keys do not respond in the browser, click the game once.

| Key | Action |
| --- | --- |
| Arrow keys | Aim at a room |
| Hold **Shift** | Scan the aimed room, then turn it into a blueprint (doors open, cameras and lasers switch off) |
| Shift + Arrow | Push a room on a rail one cell (it swaps with the room next to it) |
| Shift + 1 / 2 / 3 | Skip a machine room ahead by 1–3 beats (Chapter 2) |
| W A S D | Look around the building |
| ] | Switch the right panel (Mission / Log) |
| Enter | Confirm, next line of dialogue |
| Esc | Pause (continue, restart, settings, guide, stage select) |

**Rules in short**

- **Release brings it back.** A change lasts only while Shift is held. Release too early and a pushed room slides back — with DASH inside.
- **Scan first (from Chapter 1).** Any room can be aimed at. Holding Shift scans it for 0.5 s. A room with a device opens its blueprint, an empty room shows **NO SIGNAL**, and some rooms hide a **trap**. Scanned rooms are remembered.
- **TRACE.** Holding Shift raises TRACE slowly. Each action adds a small fixed cost, shown as **+N TRACE** where it happened: starting an operation, pushing a room, each skipped beat, a blocked attempt, a trap. Terminals and relays lower it. At 100 a countdown starts, and when it ends you are traced.
- **Stars.** Reach the goal to clear a request. Each extra mission (a terminal, a TRACE limit, staying off camera) is one more star. The stage list shows which missions you have achieved.

## Known issues

_(Filled in after the final QA pass.)_

## Credits & AI disclosure

**Made by** ReaHRineu (design, direction, dialogue review, playtesting).

**Third-party assets**

- **Font:** [Galmuri](https://github.com/quiple/galmuri) by Lee Minseo — SIL Open Font License 1.1 (`Art/Export/font/LICENSE-Galmuri-OFL.txt`).
- **Sound effects:** cut and processed from Unity Asset Store packages, used under their Asset Store licences — *UI Sfx 8-Bit Pack* (Tremowaves), *True 8-bit Sound Effect Collection - Lite* (AudioJackGames), *8 Bits Elements* (Game Sound Solutions), *Fast UI Sounds* (AD Sounds), *SoundBits Free Sound FX Collection* (SoundBits). These licences do not allow redistributing the source audio, so these files are **not in this repository** (`Unity/Assets/_Project/Audio/ThirdParty/` is ignored). A clone of this repository plays without those effects.
- **Code:** `tools/art/vendor/pixelstudio/pixelstudio.py` from [Gamezxz/pixel-art-studio](https://github.com/Gamezxz/pixel-art-studio) (MIT, commit `f8c2466`), copied unmodified; license in the same folder.

**Made for this game (with AI):** the music was composed in code with Claude Code and is synthesized by the project's own scripts (`tools/audio/`) — no recorded music samples and no audio-generation AI. Rooms, devices, UI and effects are drawn by Python recipes (`Art/recipes/`, `tools/art/`), also written with Claude Code.

**AI use**

- Character sprites, dialogue portraits and the main menu scene were generated with [PixelLab](https://pixellab.ai) (AI pixel-art generation) and then edited by recipes (cropping, mirroring, pixel edits for expressions). Source images: `Art/Source/pixellab/`.
- Most of the code, the music (composed as code), the art recipes, the sound selection and processing, the automated tests and the draft dialogue were produced with an AI coding agent (Claude Code, Anthropic) under the author's direction. Game design decisions, dialogue review, final art and sound choices and playtesting were done by the author.

## Building from source

1. Open the `Unity/` folder with Unity **6000.6.0f1**.
2. Run **GameOff → Setup MVP-1** to regenerate the level data and the scene (`Assets/_Project/Scenes/Main.unity`).
3. **GameOff → Build Web** writes the WebGL build to `Builds/Web/`. It is Brotli-compressed, so serve it with `Content-Encoding: br` (or enable Decompression Fallback in the Web player settings for hosts that do not).

Third-party sound effects are not included (see Credits).

## License

_(To be decided before submission.)_
