# TaskAGI HyperVoice v5 API

A text-to-speech API. You send text and a voice name, and get back a link to an MP3.

This describes how the live service behaved in December 2026, which differs in
places from TaskAGI's own documentation. Anything marked *untested* comes from
TaskAGI and hasn't been tried.

## Quick start

```bash
curl -X POST https://taskagi.net/api/hypervoice/v5/tts \
  -H "Authorization: Bearer $HYPERVOICE_KEY" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json" \
  -d '{"text": "[sad] I can not believe you came back.", "voice": "Amina", "speed": 1.0}'
```

```json
{
  "success": true,
  "audio_url": "https://taskagi.net/public/storage/resources/audio/hypervoice_….mp3",
  "message": "Audio generated successfully"
}
```

## Basics

| | |
|---|---|
| Base URL | `https://taskagi.net/api/hypervoice/v5` |
| Authentication | `Authorization: Bearer <key>` on every call |
| Get a key | <https://taskagi.net/service/hypervoice/studio/api> (the app doesn't link here: it links to the author's affiliate sign-up, <https://taskagi.net/go/modsoftman>, and says where the key is) |
| Rate limit | 60 requests, probably per minute. The `X-RateLimit-Remaining` header shows what's left. |
| Response time | 1 to 2 seconds for a short sentence |

| Endpoint | Purpose |
|---|---|
| `GET /voices` | List voices |
| `POST /tts` | Generate speech |
| `POST /clone` | Generate speech in the voice of an uploaded recording (*untested*) |
| `POST /clones` | Save a cloned voice (*untested*) |
| `DELETE /clones/{id}` | Delete a cloned voice (*untested*) |
| `GET /account` | The minutes used and left. TaskAGI doesn't document this. |
| `GET /usage` | The same minutes, without the rest of the account. Also undocumented. |

## POST /tts

Send JSON.

| Field | Type | Required | Options |
|---|---|---|---|
| `text` | string | Yes | Keep to 2,000 characters. Over 5,000 is rejected; in between is *untested*. Can include [directions](#directions). |
| `voice` | string | Yes | See [Which value to send](#which-value-to-send) |
| `speed` | number | No | 0.5 to 1.5, default 1.0. Library voices fail above 1.5, although 2.0 is documented. |
| `language` | string | No | `en`, `fr`, `de`, `es`, `it`, `pt`, `ja`, `zh` or `ko`. TaskAGI says it is detected if left out. |
| `format` | string | No | `wav`, `mp3` or `webm`, but you always get an MP3 |
| `emotion` | object | No | Has no measurable effect. Use directions in the text instead. |

About the audio:

- `audio_url` needs no key, so don't send yours when downloading.
- Download the file straight away, as it isn't known how long the link lasts.
- It is mono: 48 kHz for library voices, 24 kHz for standard voices.
- The same request gives a different performance each time. Save the ones you like.
- Each clip has silence at both ends: about 0.05 to 0.1 seconds at the start, and 0.35 to 0.4 at the end. This was measured (below -50 dB) on only three short clips, from Amina and Nadia at normal speed.

## Directions

Text in square brackets controls how the words are spoken, and isn't read aloud.

### Tags for any library voice

| Tag | Effect |
|---|---|
| `[happy]` | Higher pitch |
| `[sad]` | Slower, quieter and flatter. The strongest effect. |
| `[angry]` | Higher pitch on some voices, subtle on others |
| `[fearful]` | Higher pitch, with less variation |
| `[disgusted]` | Much slower and lower |
| `[surprised]` | Slower and higher |
| `[whispering]` | Much quieter and breathier |
| `[awe]` | Changes the delivery of the whole line |
| `[laugh]` | Adds a giggle where it is. At the start of the text, it sometimes adds another at the end. In the middle of a sentence, there is only the one. |
| `[sigh]`, `[yawn]`, `[cough]`, `[breathe]` | Makes the sound, then continues normally |
| `[clear_throat]`, `[gasp]`, `[sniff]`, `[inhale]`, `[exhale]` | The same. Only the studio lists these, but all five made real sounds through the API, in one line by Nadia. |

Put the tag at the start of the text, or at the words where it should take effect. TaskAGI shows several in one text, which scripts can have too (*untested* through the API):

```text
[happy] I got the job! [sigh] The commute will be rough, though. [whispering] Don't tell anyone yet.
```

It mentions the spellings `[whisper]` and `[laughs]` too (*untested*).

### Free-form directions

A description in your own words shapes what comes next. For example:

```text
[slowly, with quiet menace] Sit down.
```

TaskAGI says that this is for voices with `"directable": true`. The other library voices seemed to follow it just as well when they were tried by ear on TaskAGI's website, so script2audio allows it for them all.

### TaskAGI's own advice

This comes from the tips and the lists in TaskAGI's studio, as they were on 2026-12-22. They aren't in its documentation. The studio calls itself version 6, but there is no version 6 of this API. Apart from the sounds, what is new here is *untested* through it.

- **Punctuation is timing.** A comma makes a pause, an em dash a beat, and an ellipsis a hesitation.
- **Directions can be combined,** one straight after the other. `[whisper][excited]` sounds conspiratorial.
- **One emotion for each request works best,** at the start of the text. Sounds, such as `[sigh]` and `[laugh]`, can go anywhere in it.
- **The sounds that it lists** are `[clear_throat]`, `[cough]`, `[sigh]`, `[breathe]`, `[laugh]`, `[yawn]`, `[gasp]`, `[sniff]`, `[inhale]` and `[exhale]`.
- **The short directions that it suggests** are `[excited]`, `[surprised]`, `[warm]`, `[angry]`, `[sad]`, `[curious]`, `[deadpan]` and `[sarcastic]`.
- **Its longer ones are written as if to an actor,** such as `[trail off, unsure of yourself]`.

### Limits

- Tags have no strength setting.
- Standard voices drop tags without acting on them.
- TaskAGI documents no way to add a timed pause or a sound effect.

## GET /voices

Optional query filters, which can be combined: `language`, `gender` (`male` or
`female`) and `category`. They don't affect the `standard` list.

| Field in the reply | Contents |
|---|---|
| `voices` | The library: 373 voices, 173 of them English |
| `standard` | 33 simpler, lower-quality voices |
| `clones` | Your saved cloned voices |
| `languages`, `formats` | The documented options for `/tts` |

A library voice (shortened):

```json
{
  "id": 153,
  "name": "Amina",
  "gender": "Female",
  "language": "en",
  "age": "Middle Aged",
  "category": "library",
  "description": "Warm, inviting West African female voice, …",
  "sample": "https://taskagi.net/public/storage/resources/voice-samples/Amina.mp3",
  "avatar": "",
  "tags": ["warm", "inviting"],
  "directable": false
}
```

- `sample` is a recording of the voice, so you can preview it without generating anything. Like generated audio, it needs no key.
- Names are unique. `avatar` is empty for most voices, and is only a generic picture for the rest.
- `age` is `Young`, `Middle Aged` or `Elderly`.
- `category` is `library` for most voices. For the rest it starts with `generic`.
- Voices exist in more languages than `/tts` lists: `ar`, `de`, `en`, `es`, `fr`, `he`, `hi`, `it`, `ja`, `ko`, `nl`, `pl`, `pt`, `ro`, `ru`, `sv`, `tr` and `zh`.

The voices that the GUI calls "standard" aren't these: they are the library voices and clones that aren't directable, because scripts can't use TaskAGI's standard voices. The GUI only shows that, and filters by it, as it makes no difference to what they can be given.

Standard voices have only `id`, `name`, `gender`, `language` (in words, such as
"British English") and `sample`.

A clone, which is saved at TaskAGI's website or with `POST /clones`:

```json
{
  "id": "clone_Dad",
  "clone_id": 42,
  "name": "Dad",
  "type": "clone",
  "tier": "instant",
  "directable": false,
  "languages": [],
  "sample": "https://taskagi.net/public/storage/hypervoice/clones/clone_…_dad_….wav",
  "created_at": "2026-12-18 17:02:48"
}
```

- `id` is what to send as `voice`, and `clone_id` is the number that deletes it.
- `sample` is the recording it was made from, a WAV file rather than an MP3.
- `languages` was empty for both of the clones seen, which the GUI takes to mean any language.
- **A voice made from a prompt at TaskAGI's website is listed as a clone too.** TaskAGI seems to generate about 30 seconds of speech from the prompt, and then clone that. It reads out directions, as other clones do.
- **A clone doesn't follow directions.** Whatever is in square brackets, a tag or a free-form mood, is read out as words, so a clone can only be given plain text. script2audio reports a mood for a clone as a mistake. `directable` makes no difference to this.

### Which value to send

| Kind of voice | Send as `voice` | Example |
|---|---|---|
| Library | Its `name`, in upper or lower case. **The numeric `id` gives a 404.** | `"Amina"` |
| Standard | Its `id` | `"af_alloy"` |
| Clone | Its `id`, which `GET /voices` gives as `clone_` and its name. TaskAGI's documents say `clone_` and its number instead, and script2audio accepts both. The `id` works with `/tts`; the number is *untested*. | `"clone_Dad"` |

### Directable voices

The GUI chooses default voices from this list, so `api/VoiceDefaults.cs` has a copy of it.

| Language | Female | Male |
|---|---|---|
| English | Darlene, Luna, Maisie, Mia, Nadia, Sarah, Veronica, Wendy, Zadie, Zoe | Alex, James, Levi, Nate, Ronald, Rupert, Simon, Trevor, Victor |
| Spanish | Marta, Ximena, Xochitl | Gonzalo, Salvador |
| Portuguese | Larissa, Patricia | |
| French | Hélène | |
| German | Carina | |

### Standard voices

| Language | Female | Male |
|---|---|---|
| American English | `af_alloy`, `af_aoede`, `af_bella`, `af_jessica`, `af_kore`, `af_nicole`, `af_nova`, `af_river`, `af_sarah`, `af_sky` | `am_adam`, `am_echo`, `am_eric`, `am_fenrir`, `am_liam`, `am_michael`, `am_onyx`, `am_puck` |
| British English | `bf_alice`, `bf_emma`, `bf_isabella`, `bf_lily` | `bm_daniel`, `bm_fable`, `bm_george`, `bm_lewis` |
| French | `ff_siwis` | |
| Hindi | `hf_alpha`, `hf_beta` | `hm_omega`, `hm_psi` |
| Italian | `if_sara` | `im_nicola` |

## GET /account

The reply also has the user's name and email address, so don't print or store it. Shortened:

```json
{
  "success": true,
  "user": { "created_at": "2026-12-16T12:53:47.000000Z" },
  "plan": { "id": 9, "name": "Lifetime", "minutes_limit": 300 },
  "usage": { "minutes_used": 17.25, "remaining_minutes": 282.75, "usage_percentage": 6 },
  "stats": { "clone_count": 0, "total_generations": 256 }
}
```

- Asking uses no minutes.
- The minutes are up to date as soon as `/tts` replies, and are rounded to two decimals, so a word or two may not change them.
- They seem to be charged by the length of the text, at about 750 characters a minute, rather than the length of the audio: 278 characters, which gave 18.7 seconds of audio, used 0.37 minutes. This was measured once. The GUI uses it to estimate what a script will cost, in `api/UsageMeter.cs`, and counts the directions too, though it isn't known whether TaskAGI does.
- Nothing says when the minutes reset. TaskAGI's website only says that they renew every month and that unused ones aren't carried over. So the user sets the day of the month in the GUI, with Audio > Set TaskAGI Key, and it is the 1st until they do. `NextReset` in `api/UsageMeter.cs` works out the date from it.

## Voice cloning

Everything in this section is *untested*.

**`POST /clone`** generates speech from a recording without saving the voice.
Send `multipart/form-data`. The reply has the same fields as for `/tts`.

| Field | Required | Notes |
|---|---|---|
| `text` | Yes | Up to 5,000 characters |
| `speaker_audio` | Yes | The recording to copy |
| `speed`, `format`, `language` | No | As for `/tts` |

**`POST /clones`** uploads a recording and saves the voice for reuse. It is then
listed under `clones` in `GET /voices`. The reply has `success`, `clone` and `message`.

| Field | Required | Notes |
|---|---|---|
| `name` | Yes | Up to 100 characters |
| `audio` | Yes | A recording, ideally 5 to 30 seconds long |
| `description` | No | Up to 500 characters |

**`DELETE /clones/{id}`** deletes a saved voice, using its numeric id.

## Errors

Check the HTTP status first, as not every error reply has a `success` field.
`message` holds the explanation.

| Status | Meaning | Retry? |
|---|---|---|
| 401 | Missing or wrong key | No |
| 403 | Out of quota (*untested*) | No |
| 404 | Unknown voice, or a numeric library id | No |
| 422 | Invalid field. `errors` lists the problems by field name. | No |
| 429 | Too many requests (*untested*) | Yes, after a wait |
| 500 | Server error (*untested*) | Yes |
| 502 | The speech engine failed (`"error": "engine_rejected"`) | Yes, unless the speed is over 1.5 |

## Sources

- [TaskAGI's documentation](https://taskagi.net/documentation#hypervoice)
- [The HyperVoice product page](https://taskagi.net/hypervoice), which has its own API instructions
