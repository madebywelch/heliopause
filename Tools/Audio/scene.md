# Before ordering a sound

Keep a `scene` in the recipe beside the exact prompts. See [Foldray](auditions/foldray.json).
Read the Almanac and the trigger first. Mark estimates as such.

| Field | Write down |
| --- | --- |
| view | What the player just did, what moves on screen and why the ear needs it |
| scale | Each thing touching another, its size, mass, speed, material and give |
| time | Start and length of each movement in milliseconds, lead, supports and return to silence |
| ear | Direction, height and distance, room, surfaces, intervening walls, air and weather |
| intent | Feeling, real recording or film to match, specific wrong sounds to reject |
| repeat | How often and how close together, what wins a collision, level and fade |

## From the sheet to a take

[ElevenLabs Playground, Sound Effects FAQ](https://elevenlabs.io/docs/creative-platform/playground/sound-effects)
gives **450 characters** per prompt and recommends separate generations mixed by hand
for complex effects. Give each layer its own physical action, material, scale, perspective,
attack and release. Describe linked motion in order using “then” and give its duration.
Keep only the exclusions that matter. The [prompting guide](https://elevenlabs.io/docs/overview/capabilities/sound-effects)
warns that exact counts can drift even with v3. Cut to picture yourself.

[Create sound effect API](https://elevenlabs.io/docs/api-reference/text-to-sound-effects/convert)
lists 0.5 to 30 seconds or automatic duration. Our v2 generator clamps to 0.5 to 22.
Order room for tails. Influence runs from 0 to 1, API default 0.30, ours 0.45.
Raise it for closer adherence and less variation, lower it to explore.

Order at least eight takes per sound across two or three distinct wordings.
Listen at matched levels, check timing, spectrum and noise, and log rejects and
zero-based picks in the bead. Layer only where something is missing. Keep the
offsets and gains. Master quietly at -34 LUFS for a fingertip, -30 for a hand,
-27 for moving mass. [Gate](gate.md) the decoded result and listen again beside
the picture. Keep audition mixes separate from installed clips.
