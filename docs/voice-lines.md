# Voice Lines

How to make spoken lines with ElevenLabs, and which recordings in the game are AI-made. Guns, engines and the rest are in
[sound effects](sound-effects.md). When a line plays and what it
says is in the [content roadmap](content-roadmap.md); file names are in the [content data spec](content-data-spec.md).

## Voices

| Voice | Name in Rob's ElevenLabs account | Used for |
|---|---|---|
| The Commander: late 50s, American, very deep, tired but steady | `Stratezone - Commander` | Briefings of missions he is in |
| The dispatcher: mid 30s, American, low, smooth and composed | `Stratezone - Dispatcher` | Warnings, and briefings of missions without him |

Use the saved voice for every line that person speaks. Never design a second one for the same person.

Every line belongs to one of them, so nothing is recorded twice.

## Recordings

Steam asks for AI-made audio to be declared, so every recording is listed here.

| File in `game/assets/audio/voice/en/` | Voice | Made with |
|---|---|---|
| `mission.mission_first_landing.briefing_body.wav` | Commander | ElevenLabs Voice Design v4, 2026-12-22 |
| `mission.mission_wells_at_the_ridge.briefing_body.wav` | Commander | ElevenLabs v4, 2026-12-22 |
| `voice.dispatch.*.wav`, all 28 | Dispatcher | ElevenLabs v4, 2026-12-22 |

## The rule that matters

How a voice sounds goes in the voice. How a line is said goes in brackets.

- Age, pitch, roughness and pace belong in the description of a designed voice. "Low voice" in brackets does not make a
  voice low.
- Brackets carry a few words of mood in front of the words they apply to: `[calm, weary]`, `[firm, steady]`.
- Send no stability or similarity settings. The defaults are the baseline.

## A new line from a saved voice

1. Settle the text first. A changed word means a new recording.
2. `POST https://api.elevenlabs.io/v1/text-to-speech/<voice_id>?output_format=pcm_24000` with the account's key in the
   `xi-api-key` header. `GET /v2/voices` lists the voice ids.

   ```json
   {
     "model_id": "eleven_v4",
     "text": "[calm, weary] We've lost contact with the rest of our people. [firm, steady] Secure the landing zone and its resources, and clear out the hostile force."
   }
   ```

3. The answer is raw 16-bit mono sound at 24,000 Hz. Save it as a WAV.
4. Bring the spoken parts to about -19 dB with one plain volume change, so every line is equally loud. Don't use
   automatic loudness filters.
5. Add no radio sound. `MissionRadio.cs` does that in the game.
6. Save it under its text key, run `tools/godot.ps1 -Import`, then run `tools/verify_radio.gd` and add it to the table
   above.

## The dispatcher's warnings

- Her lines are the `voice.dispatch.<warning>.<number>` texts in `en.json`. The numbers are versions of the same warning,
  and she takes turns with them. Another version only needs a text and a recording with the next number.
- She leaves out names and numbers ("Unit under attack."), because the alert list shows them.
- Record each one on its own, with `[calm, composed]` for good news and `[steady, focused]` for trouble, and cut the
  silence from both ends.
- Have every recording read back by `POST /v1/speech-to-text` (`scribe_v1`). A short line can lose its first sound:
  "Commander under attack." came out as "Mander" until the text began with `... ` after the brackets.
- Which warning comes first and how long she keeps quiet afterwards is at the top of `Dispatcher.cs`.
- `tools/verify_dispatcher.gd` checks all of it. With `--capture` it saves every warning as she says it in the game.
  Add `-GodotArgs @('--audio-driver','Dummy')` to keep that off the speakers.

## A new voice

`POST https://api.elevenlabs.io/v1/text-to-voice/design?output_format=pcm_24000` returns three versions and saves none.

```json
{
  "model_id": "eleven_ttv_v4",
  "guidance_scale": 7.5,
  "voice_description": "Native English, neutral American. Male, late 50s. Studio quality. Persona: weary veteran field commander. Emotion: calm, tired, resolute. Very deep, low-pitched bass voice, gravelly and resonant, staying low from the first word to the last. Speaks at an even, unhurried pace and gives orders quietly and plainly, never raising his voice or his pitch.",
  "text": "<a real line that person says, 100 to 1,000 characters>"
}
```

- Keep the description in that order: language, gender and age, quality, persona, emotion, then one or two sentences on
  sound and pace.
- Leave out words like "radio", "phone" and "echo". They spoil the recording.
- `guidance_scale` is how strictly the description is followed. 5 is normal and 7.5 is the most this model takes. The
  Commander needed 7.5, because at 5 the "low" voices came out at an ordinary pitch.
- Measure the pitch instead of trusting a label. The Commander sits around 122 Hz; the first tries sat between 138 and
  160.
- The dispatcher's description, also at 7.5: "Native English, neutral American. Female, mid 30s. Studio quality. Persona:
  brilliant, unflappable operations officer. Emotion: composed, quietly confident, a hint of warmth. Very low-pitched
  contralto voice, smooth and velvety, staying low from the first word to the last. Speaks at an even, precise pace with
  an effortless allure, always professional, never raising her voice or her pitch."
- Describe qualities. Never name an actor or a character from another game.
- Listen to the versions through the game's radio, not only clean. Rob picks.
- Keep the chosen one with `POST /v1/text-to-voice` and `voice_name`, `voice_description` and `generated_voice_id`. Name
  it `Stratezone - <who>`. It takes one of the account's voice slots.

The API key stays outside the repository. Never write it into a file, a command or a log here.

ElevenLabs' own guides: [designing a voice](https://elevenlabs.io/docs/eleven-creative/voices/voice-design) and
[Eleven v4](https://elevenlabs.io/docs/overview/capabilities/text-to-speech/eleven-v4).
