# Lux protocol

The protocol between LuxDSP, the server, and its players. A player receives a bit-perfect PCM or DSD stream, or an
Opus stream, plays it on its device and reports its state back. `LuxHPA.Protocol` implements it; this page is enough
to write a player in another language.

Protocol version: **3**.

## Connections

A player opens two WebSocket connections to the HTTP port of the server, 8790 by default:

| Connection | Path | Carries |
|---|---|---|
| control | `/player/control` | JSON control messages, both ways |
| audio | `/player/audio` | `attach_audio` and `audio_attached`, then audio frames from the server only |

The player opens the audio connection on the host and port of the control connection. The two connections form one
session; when either closes, the session ends.

Each connection carries binary messages that form one continuous stream of frames: each write is one message, a
message may hold several frames and a frame may span several messages. Closing
the WebSocket ends the stream.

The server may answer the upgrade with 401 or 403 when the player needs a session it does not have. The answer comes
before `hello`, is not a `reject`, and is fatal as a `reject`. LuxPlayer ends with it as a reason of its own,
`SessionRefused` on `PlayerException` and on `EmbeddedPlayer`, apart from the `reject` codes and its other errors: an
application that gives the `Cookie` header of the upgrade learns from it that its session is no longer valid.

## Frames

Every frame is a 10-byte header and a body. Integers are big-endian.

| Bytes | Field | Value |
|---|---|---|
| 0–3 | magic | `LUXH` (`0x4C555848`) |
| 4–5 | kind | 1 control, 2 audio |
| 6–9 | length | body length in bytes |

| Kind | Body | Length |
|---|---|---|
| control | one JSON object, UTF-8 | 0 to 65 536 |
| audio | 44 bytes of metadata, then the audio data | 44 to 44 + 262 144 |

Audio metadata:

| Bytes | Field | Meaning |
|---|---|---|
| 0–15 | session | the session id, raw |
| 16–23 | epoch | the epoch of the block, nonzero |
| 24–31 | sequence | block number, from 0 in each epoch |
| 32–39 | position | first unit of the block |
| 40–43 | units | units in the block, nonzero |

A unit is one PCM frame, one DSD bit per channel, or one frame of the PCM that Opus decodes to, at 48 kHz. The data
holds `units` in the epoch format:

- PCM: `units × channels × ⌈valid_bits / 8⌉` bytes, interleaved, in the byte order of `endianness`. An integer sample
  keeps its significant bits at the top of its bytes.
- DSD: `units` is a multiple of 8; `units / 8 × channels` bytes, one byte of each channel in turn, bits in
  `bit_order`.
- Opus: one or more whole packets, each as `[u16 length][packet]` with a nonzero length; the lengths add up to the
  data. `units` is what the packets decode to, from the TOC of each packet (RFC 6716, section 3.1), at most 120 ms
  per packet. Only the last block of the epoch may declare fewer units than its packets decode to: the player drops
  the rest, and no block follows it.

Positions count every unit the blocks declare. For Opus they include the `codec_delay_units` of pre-skip at the start
of the epoch: the player drops them but counts them as played, so `position`, `end_position` and the positions of the
blocks stay on one scale, and the content starts at `start_position + latency_units + codec_delay_units`.

## Control JSON

A control body is a JSON object whose `type` is the message id; the writer puts `type` first, the reader takes it
anywhere. The decoder refuses anything else:

- names are snake_case; unknown and duplicate fields are refused;
- required fields are present and not `null`; an optional field (marked `?` below) may be `null` or absent, and the
  writer sends `null`;
- `u64` values travel as decimal strings without leading zeros (`"0"`, `"42"`), so that JavaScript keeps them exact;
- `SessionId` and `AudioToken` are 16 bytes as exactly 32 lower-case hex digits; `ResumeToken` is 16 bytes as
  exactly 22 characters of unpadded base64url, its two unused bits zero;
- enums are strings, the snake_case of their names; other spellings and numbers are refused;
- `u16`, `u32` and `i32` are JSON numbers;
- the writer escapes `"`, `\` and characters below U+0020 (`\b \t \n \f \r`, otherwise `\u00xx` in lower-case hex) and
  writes every other character as raw UTF-8, so both sides produce the same bytes.

Jiffies are the player clock in milliseconds, a `u32` that wraps. The server estimates the clock offset from
`hello`, `clock_status` and `playback_status`.

After `welcome`, every message carries `session`, the id of `welcome`; a message of another session is a violation.
Every `epoch` is nonzero. The field tables below omit `session`.

## Handshake

```mermaid
sequenceDiagram
    participant P as player
    participant S as server
    Note over P,S: control connection
    P->>S: WebSocket upgrade, /player/control
    S->>P: 101, or 401 / 403
    P->>S: hello
    S->>P: welcome or reject
    Note over P,S: audio connection
    P->>S: WebSocket upgrade, /player/audio
    S->>P: 101, or 401 / 403
    P->>S: attach_audio
    S->>P: audio_attached or reject
    Note over P,S: control connection
    S->>P: session_ready
    S->>P: server_volume
```

1. The player opens the control connection and sends `hello` first on it.
2. The server answers `welcome` with the session, a one-time audio token and the resume token, or `reject`.
3. The player opens the audio connection and sends `attach_audio` first on it.
4. The server answers `audio_attached` on the audio connection and `session_ready` on the control connection. The
   session is ready. `server_volume` follows once the server knows it; until then LuxPlayer takes `returns` as true.
5. A player the server configures, with a configuration saved on the server, gets `set_output_config` before any other
   message, then `set_log_level`. It answers `output_config_applied` and, with `applied`, `capabilities_changed` and
   `player_info_changed`. A player without a configuration gets only `set_log_level`. See
   [Output configuration](#output-configuration).

The server waits `timeout_ms` for the first frame of each connection and for the audio connection to attach.
LuxPlayer waits 10 s for each answer and answers the `heartbeat` that may arrive before `session_ready`.

### Version

`hello` and `welcome` carry `protocol_version`. The server reads a `hello` of another version, or without one, only
for its player id, name, player version and OS, records the player as refused and answers `reject` with
`protocol_version_mismatch`. The server accepts only its own version, and LuxPlayer only a `welcome` of its own: on
another it closes the connections and ends, as on that `reject`.

## Messages

| Id | Direction | Purpose |
|---|---|---|
| `hello` | player → server | opens the handshake |
| `welcome` | server → player | accepts the handshake |
| `reject` | server → player | refuses the handshake |
| `attach_audio` | player → server | first message on the audio connection |
| `audio_attached` | server → player | binds the audio connection to the session |
| `session_ready` | server → player | the handshake is complete |
| `server_volume` | server → player | whether the player reports its own levels |
| `capabilities_changed` | player → server | replaces the capabilities of `hello` |
| `player_info_changed` | player → server | replaces the information of `hello` |
| `heartbeat` | both | keepalive |
| `clock_status` | player → server | player clock |
| `error` | player → server | a player error |
| `prepare` | server → player | opens an epoch |
| `prepared` | player → server | the output is open for the epoch |
| `prepare_failed` | player → server | the epoch could not open |
| `start` | server → player | starts playing |
| `end_of_stream` | server → player | where the audio of the epoch ends |
| `credit` | player → server | cumulative byte credit |
| `playback_status` | player → server | state and position |
| `pause` | server → player | pauses |
| `resume` | server → player | resumes after `pause` |
| `pause_for` | server → player | pauses for a duration |
| `skip` | server → player | skips a duration of output |
| `resume_at` | server → player | resumes at a player clock deadline |
| `control_result` | player → server | progress of `pause_for`, `skip`, `resume_at` |
| `flush` | server → player | discards the epoch |
| `flushed` | player → server | answers `flush` |
| `stop` | server → player | closes the epoch |
| `stopped` | player → server | answers `stop` |
| `volume` | server → player | the volume of the music server |
| `volume_applied` | player → server | the gain the player holds |
| `device_volume_changed` | player → server | a level taken outside the music server |
| `ir` | player → server | a button of the LMS remote |
| `log_lines` | player → server | the lines the player logged, unsolicited |
| `set_log_level` | server → player | sets the log level |
| `log_level_applied` | player → server | answers `set_log_level` |
| `list_devices` | server → player | asks for the devices |
| `devices` | player → server | answers `list_devices` |
| `query_device` | server → player | asks what a device takes |
| `device_queried` | player → server | answers `query_device` |
| `set_output_config` | server → player | gives the output configuration |
| `output_config_applied` | player → server | answers `set_output_config` |
| `device_absent` | player → server | the configured device is missing when the player needs it |

### Handshake messages

**`hello`** (no `session`)

| Field | Type | Meaning |
|---|---|---|
| `player_id` | string | stable id: 1 to 128 ASCII letters, digits, `.`, `_`, `-` |
| `config_source` | ConfigSource | `player`: the player configures itself; `server`: the server configures it |
| `name` | string? | with `player`, 1 to 256 UTF-8 bytes, no control characters; with `server`, absent: the server keeps the name |
| `info` | PlayerInfo | what the player is and how its output is set up |
| `capabilities` | Capabilities? | the formats the player accepts |
| `player_jiffies` | u32 | player clock at sending |
| `protocol_version` | u32 | 3 |
| `resume` | SessionResume? | the session the player resumes; null opens a new one. See [Reconnection](#reconnection) |

With `config_source` `player`, `info.options`, `info.device` and `capabilities` are required. With `server` they are
absent on a new session and present on the resume of a session where a configuration applies; the server keeps what it
holds when they are absent.

**`welcome`** (carries `session`)

| Field | Type | Meaning |
|---|---|---|
| `session` | SessionId | the session |
| `audio_token` | AudioToken | for `attach_audio`; valid once |
| `heartbeat_interval_ms` | u32 | heartbeat interval, nonzero (LuxDSP: 2000) |
| `timeout_ms` | u32 | silence after which the server closes the connections and suspends the session, above the interval (LuxDSP: 10 000) |
| `protocol_version` | u32 | the version of the server |
| `resume_token` | ResumeToken | the secret a later `hello` presents in `resume` |
| `grace_ms` | u32 | how long the server keeps the session once it suspended it, nonzero (LuxDSP: 60 000) |
| `resumed` | bool | true when the session is the one `resume` asked for |

**`reject`** (no `session`)

| Field | Type | Meaning |
|---|---|---|
| `code` | RejectCode | why |
| `message` | string | readable detail, nonempty |

**SessionResume**

| Field | Type | Meaning |
|---|---|---|
| `token` | ResumeToken | the `resume_token` of the session |
| `epoch` | u64? | the epoch the player has open, or null |
| `next_sequence` | u64 | the first block of `epoch` the player has not received whole; 0 without an epoch |
| `total_granted_bytes` | u64 | the last credit the player granted in `epoch`; 0 without an epoch |

**`attach_audio`**: `audio_token` (AudioToken), the token of `welcome`.

**`audio_attached`**, **`session_ready`**: no fields.

**`server_volume`**: `returns` (bool). True: the server controls the music server, which takes the player's levels;
the player sends `device_volume_changed`. False: the player follows the music server and sends no level of its own.

### Player state

**`capabilities_changed`**: `capabilities` (Capabilities). The server prepares only formats the player declares now.

**`player_info_changed`**: `info` (PlayerInfo), with `options` and `device`.

**`heartbeat`**: `nonce` (u64). The server sends one at once and then one every `heartbeat_interval_ms`, with a
growing nonce; the player answers each with the same nonce and sends its own at the same interval. The server
suspends the session after `timeout_ms` without any message from the player, the player drops the link after two
`heartbeat_interval_ms` without a frame from the server: see [Reconnection](#reconnection).

**`clock_status`**: `player_jiffies` (u32), the player clock at sending.

**`error`**

| Field | Type | Meaning |
|---|---|---|
| `epoch` | u64 | the epoch it concerns |
| `code` | ErrorCode | what failed |
| `message` | string | readable detail, nonempty |
| `fatal` | bool | the session ends |

### Epoch

**`prepare`**

| Field | Type | Meaning |
|---|---|---|
| `epoch` | u64 | the new epoch, above every earlier one |
| `format` | AudioFormat | one of the declared formats |
| `start_position` | u64 | position of the first block |
| `latency_units` | u64 | units from `start_position` that precede the content: the delay of the DSP chain |
| `processing` | u64 | identifies the conversion and the DSP profile; an output kept open for another value reopens |
| `codec_delay_units` | u32? | non-null exactly with `opus`: the units the decoder drops at the start, its pre-skip |

The player resets its Opus decoder at every `prepare`.

**`prepared`**

| Field | Type | Meaning |
|---|---|---|
| `epoch` | u64 | the epoch |
| `format` | AudioFormat | the format of `prepare` |
| `latency_units` | u64 | the latency of `prepare` |
| `output` | OutputDevice | the output opened |

**`prepare_failed`**: `epoch` (u64), `code` (ErrorCode), `message` (string, nonempty). The epoch is closed.

**`start`**: `epoch` (u64).

**`end_of_stream`**

| Field | Type | Meaning |
|---|---|---|
| `epoch` | u64 | the epoch |
| `next_sequence` | u64 | sequence after the last block |
| `end_position` | u64 | position after the last unit |

**`credit`**

| Field | Type | Meaning |
|---|---|---|
| `epoch` | u64 | the epoch |
| `total_granted_bytes` | u64 | audio data bytes on the wire the server may have sent in the epoch so far |

**`playback_status`**

| Field | Type | Meaning |
|---|---|---|
| `epoch` | u64 | the epoch |
| `state` | PlaybackState | state of the epoch |
| `position` | u64 | position presented at the DAC at `observed_jiffies` |
| `position_quality` | PositionQuality | how the position was obtained |
| `buffered_units` | u64 | units received and not yet passed to the output; for Opus they count the units the blocks declare, the packets still queued undecoded included |
| `total_consumed_bytes` | u64 | audio data bytes consumed in the epoch |
| `underruns` | u64 | times the output ran dry in the epoch and then resumed |
| `player_jiffies` | u32 | player clock at sending |
| `observed_jiffies` | u32 | player clock when `position` was observed |

### Commands

**`pause`**, **`resume`**, **`flush`**, **`stop`**: `epoch` (u64).

**`pause_for`**, **`skip`**

| Field | Type | Meaning |
|---|---|---|
| `epoch` | u64 | the epoch |
| `command_id` | u64 | nonzero, above the previous command id |
| `duration_ms` | u32 | length of the pause, or output to skip |

**`resume_at`**

| Field | Type | Meaning |
|---|---|---|
| `epoch` | u64 | the epoch |
| `command_id` | u64 | nonzero, above the previous command id |
| `deadline_jiffies` | u32 | player clock at which the resume point reaches the DAC |

**`control_result`**

| Field | Type | Meaning |
|---|---|---|
| `epoch` | u64 | the epoch of the command |
| `command_id` | u64 | the command |
| `phase` | ControlPhase | how far the command has come |
| `position` | u64 | position presented at the DAC |
| `position_quality` | PositionQuality | how the position was obtained |
| `advanced_units` | u64? | units actually skipped; only with `completed` or `superseded` |
| `error` | ErrorCode? | present exactly with `rejected` |

**`flushed`**: `epoch` (u64).

**`stopped`**: `epoch` (u64), `position` (u64), the position presented at the DAC when the epoch closed.

### Volume

**`volume`**

| Field | Type | Meaning |
|---|---|---|
| `epoch` | u64 | the epoch |
| `left_gain_q16_16` | i32 | gain the music server sends, Q16.16, 0 to 65 536 |
| `right_gain_q16_16` | i32 | as left |
| `neutral_volume` | i32 | where the music server volume lies on its scale, 0 to 100 |
| `fixed` | bool | the music server holds the level fixed: both gains 65 536, `neutral_volume` 100, `reported` false |
| `reported` | bool | the volume answers the player's latest `device_volume_changed`: the player keeps its level |

**`volume_applied`**

| Field | Type | Meaning |
|---|---|---|
| `epoch` | u64 | the epoch |
| `left_gain_q16_16` | i32 | gain the player holds, 0 to 65 536 |
| `right_gain_q16_16` | i32 | as left |
| `device` | DeviceVolume? | what the hardware control holds; null when none was written |
| `player_silence` | bool | the player outputs silence itself for gain 0 |

**`device_volume_changed`**

| Field | Type | Meaning |
|---|---|---|
| `neutral_volume` | i32 | where the level lies on the player's device scale, 0 to 100 |
| `device` | DeviceVolume | what the hardware control holds |

### Remote

**`ir`**: `player_jiffies` (u32), when the button was pressed; `code` (u32), the code of the button in the IR file of
LMS. The server passes it to LMS.

### Log

**`log_lines`**: the player sends the lines it logs at the level of `set_log_level` or above, in the order they were
written, without a request.

| Field | Type | Meaning |
|---|---|---|
| `dropped` | u64 | lines the player dropped since the previous batch |
| `lines` | [LogLine] | the UTF-8 bytes of the component and message of each line plus 80 per line, at most 10 240 |

**`set_log_level`**, **`log_level_applied`**: `request_id` (u64, nonzero), `level` (LogLevel).

### Output configuration

A player with `config_source` `server` takes its output from the server. Each request carries a `request_id` (u64,
nonzero) chosen by the server, and its answer carries it back. A player with `config_source` `player` answers each of
the three requests with `output_config_applied` `rejected` and `not_configurable`; LuxDSP does not send them to it.

**`list_devices`**: `request_id`.

**`devices`**

| Field | Type | Meaning |
|---|---|---|
| `request_id` | u64 | the one of the request |
| `backends` | [OutputBackend] | the native backends of the build of the player, each once, without `stdout` |
| `devices` | [ListedDevice] | the devices, at most 128 |
| `error` | string? | why the list is empty, when the player could not read it |

The devices count at most 30 720 bytes together: the UTF-8 bytes of the texts of each device plus 96, and of each of
its controls plus 48. A player with more devices sends the ones that fit and logs the rest.

**`query_device`**: `request_id`; `device` (DeviceRef).

**`device_queried`**: `request_id`; `device` (DeviceRef); `capabilities` (DeviceCapabilities?), null when the read
failed; `hardware_volume` (bool), whether the device has the control that hardware volume drives; `error` (string?).
A player asked for the device it has open answers without opening it again: with its last read, and on Core Audio with a
new one.

**`set_output_config`**: `request_id`; `config` (OutputConfig).

**`output_config_applied`**

| Field | Type | Meaning |
|---|---|---|
| `request_id` | u64 | the one of the request |
| `result` | ConfigResult | `applied`, `rejected` or `device_absent` |
| `code` | ConfigError? | why, exactly with `rejected` |
| `message` | string? | readable detail, nonempty, exactly with `rejected` |

- `applied`: the player plays with the configuration and declares next, in the same session or in the one it
  reconnects with at once, `capabilities_changed` and `player_info_changed`.
- `rejected`: the player stays as it was. When the device of the configuration saved on the server, the one sent before
  `set_log_level`, is listed and does not open, as when another program holds it, the player keeps that configuration,
  tries the device again and, once it opens, declares `capabilities_changed` and `player_info_changed`.
- `device_absent`: the device is not in the list of the player, or the default device of the system does not open. The
  player keeps the configuration, declares no formats and waits for the device. It comes only at the start of a
  session; a configuration given later with a missing device is `rejected` with `device_unreadable`.

**`device_absent`**: `device` (DeviceRef). The player sends it, unasked, when the configured device is missing at a
`prepare`, and answers that `prepare` with `prepare_failed` and `device_open_failed`. When the device returns, the
player declares it with `capabilities_changed` and `player_info_changed`.

The server sends `prepare` only to a player that declared its formats; a player without formats answers it with
`prepare_failed` and `unsupported_format`.

## Records

**AudioFormat**, tagged by `format`:

| `format` | Fields |
|---|---|
| `pcm` | `sample_type` PcmSampleType; `valid_bits` u16; `slot_bits` u16; `endianness` Endianness; `sample_rate_hz` u32; `channels` u16 |
| `dsd` | `packing` DsdPacking; `layout` DsdLayout; `bit_rate_hz` u32 (2 822 400 for DSD64); `channels` u16; `bit_order` DsdBitOrder |
| `opus` | `sample_rate_hz` u32, 48 000; `channels` u16, 2 |

Rates and channels are nonzero. The bitrate of Opus is a setting of the encoder, not part of the format. An integer
PCM sample has `slot_bits` 16, 24 or 32 and `valid_bits` from 16 to `slot_bits`; a float sample has `valid_bits` =
`slot_bits` = 32 or 64. `slot_bits` is the container on the device; the wire carries `⌈valid_bits / 8⌉` bytes.

**Capabilities**: `formats` [AudioFormat], 1 to 64 without duplicates; `max_audio_payload` u32, the largest audio
data per block the player takes, 1 to 262 144.

**PlayerInfo**: `version`, `platform`, `options`?, `device`?. Its strings are at most 256 UTF-8 bytes without control
characters; the required ones are nonempty. Rate lists hold at most 64 nonzero rates; a device declares at most 64
PCM, native DSD and DoP entries together.

| Record | Fields |
|---|---|
| `version` | `version` string |
| `platform` | `os` string (`linux`, `macos`, `windows`…); `os_version` string?; `arch` string (`x86_64`, `aarch64`…); `host_name` string? |
| `options` | `dsd` DsdOutput?; `rates_hz` [u32]? (nonempty); `pcm_sample` DeviceSample?; `access` DeviceAccess; `volume` VolumeControl; `follows_server` bool; `mixer` string?; `output_buffer_bytes` u32; `device_buffer` BufferRequest?; `device_period` PeriodRequest?; `io` OutputIo?; `realtime_priority` u32?; `rate_change_delay_ms` u32; `dsd_switch_delay_ms` u32 |
| `device` | `backend` OutputBackend; `id` string; `name` string?; `capabilities` DeviceCapabilities?; `query_error` string?; `applied` AppliedBuffer? |
| DeviceCapabilities | `pcm` [PcmSupport]; `native_dsd` [NativeDsdSupport]; `dop` [DopSupport] |
| PcmSupport | `sample` DeviceSample; `access` DeviceAccess?; `rates_hz` [u32]; `range` {`min_hz`, `max_hz`}? |
| NativeDsdSupport | `word` DsdWord; `access` DeviceAccess?; `bit_rates_hz` [u32] |
| DopSupport | `carrier` DeviceSample; `access` DeviceAccess?; `bit_rates_hz` [u32] |
| AppliedBuffer | `sample_rate_hz` u32 (nonzero); `buffer_frames` u32?; `period_frames` u32?; `delay_us` u32? |
| DsdOutput | tagged by `transport`: `native` with `word` DsdWord, or `dop` with `carrier` DeviceSample? |
| BufferRequest | `{"milliseconds": n}` or `{"frames": n}` |
| PeriodRequest | `{"count": n}` or `{"frames": n}` |
| OutputBackend | `"alsa"`, `"oss"`, `"coreaudio"`, `"wasapi"`, `"asio"`, `"stdout"`, or `{"external": {"provider": "…"}}` for an output of the application that embeds the player |

`follows_server` true: the player applies the level of `neutral_volume` on its device scale, mutes on gain 0 and goes
to unity when the music server holds the level fixed; an application that embeds LuxPlayer may hold a lower gain there.

**OutputDevice**: `format` DeviceFormat; `access` DeviceAccess?; `volume` VolumeControl; `delay_us` u32?, from writing a
sample to its presentation at the DAC.

**DeviceFormat**, tagged by `format`: `pcm` with `sample_rate_hz` u32, `sample` DeviceSample, `device_rate_hz` u32?
(the hardware rate, when the system converts); `dsd` with `transport` DsdTransport, `bit_rate_hz` u32.

**DeviceVolume**, tagged by `unit`: `decibels` with `left_centi_db` i32?, `right_centi_db` i32? (hundredths of a dB,
null is minus infinity), `muted` bool; `steps` with `left`, `right`, `minimum`, `maximum` i32 (steps within the
range), `muted` bool.

**OutputConfig**

| Field | Type | Meaning |
|---|---|---|
| `device` | DeviceRef | the device; `stdout` without `id` writes to the standard output |
| `volume` | VolumeControl | who applies the volume |
| `mixer` | MixerChoice? | the hardware volume control, with `hardware` on ALSA or ASIO |
| `dsd` | DsdChoice? | the DSD output; null plays no DSD |
| `access` | DeviceAccess | |
| `max_rate_hz` | u32? | nonzero: the standard rates up to it; not with `rates_hz` |
| `rates_hz` | [u32]? | 1 to 20 nonzero rates; not with `max_rate_hz` |
| `output_buffer_kib` | u32? | the output buffer of the player; null takes its default |
| `device_buffer` | BufferRequest? | |
| `device_period` | PeriodRequest? | |
| `pcm_sample` | DeviceSample? | the sample the player is limited to |
| `io` | OutputIo? | |
| `alsa_double_open` | bool | ALSA opens the device twice |
| `alsa_pcm_bridge` | bool | ALSA opens PCM at 44.1 kHz between PCM and native DSD at the same rate |
| `realtime_priority` | u32? | of the output thread |
| `rate_change_delay_ms` | u32 | pause around a rate change, half before the output opens again and half after |
| `dsd_switch_delay_ms` | u32 | pause around a switch between PCM and DSD, split the same way |
| `idle_close_seconds` | u32? | idle time after which the output closes; null keeps it open |

Whether the fields fit together, and fit the backend, is the player's to check: a configuration it cannot play is
`rejected` with `invalid_value`. The DSD outputs of each backend:

| Backend | DsdChoice |
|---|---|
| ALSA | all |
| WASAPI | `dop`, `dop24`, with exclusive access |
| ASIO | `dop`, `native` |
| CoreAudio | `dop` |
| OSS | `dop` |
| stdout | `dop`, `u8`, `u16le`, `u32le` |

**DeviceRef**: `backend` OutputBackend; `id` string?, the stable id of the device list; null is the default device of
the system for the backend.

**ListedDevice**: `backend` OutputBackend; `id` string; `name` string; `description` string?, for ALSA the readable
name of the device; `mixers` [MixerChoice], at most 32: the controls of the ALSA card, or the WASAPI endpoints of the
DAC of an ASIO driver; empty for the other backends.

**MixerChoice**: `name` string; `index` u32?, of an ALSA control; `id` string?, of a WASAPI endpoint.

**LogLine**: `player_jiffies` u32, when the line was logged; `level` LogLevel; `component` string (1 to 32 bytes);
`message` string (1 to 4096 bytes); no control characters.

## Enumerations

| Enum | Values |
|---|---|
| RejectCode | see [Errors](#errors) |
| ErrorCode | `stale_command`, `invalid_state`, `unsupported_format`, `device_open_failed`, `device_io`, `buffer_overflow` |
| PlaybackState | `idle`, `buffering`, `playing`, `paused`, `scheduled`, `skipping`, `draining`, `ended`, `failed` |
| ControlPhase | `applied`, `completed`, `superseded`, `rejected` |
| PositionQuality | `unavailable`, `estimated`, `measured` |
| LogLevel | `error`, `warn`, `info`, `debug` |
| PcmSampleType | `signed_integer`, `float` |
| Endianness | `little`, `big` |
| DsdPacking | `raw` |
| DsdLayout | `interleaved` |
| DsdBitOrder | `msb_first`, `lsb_first` |
| DeviceSample | `s16_le`, `s16_be`, `s24_packed_le`, `s24_packed_be`, `s24_in32_le`, `s32_le`, `s32_be`, `f32_le` |
| DsdWord | `u8`, `u16_le`, `u16_be`, `u32_le`, `u32_be` |
| DsdTransport | `native8`, `native16`, `native32`, `dop` |
| DeviceAccess | `shared`, `exclusive` |
| VolumeControl | `software`, `hardware`, `fixed` |
| OutputIo | `auto`, `read_write`, `memory_mapped` |
| ConfigSource | `player`, `server` |
| DsdChoice | `dop`, `dop24`, `dop24_3`, `native`, `u8`, `u16le`, `u16be`, `u32le`, `u32be` |
| ConfigResult | `applied`, `rejected`, `device_absent` |
| ConfigError | `invalid_value`, `backend_unavailable`, `mixer_absent`, `device_unreadable`, `no_formats`, `not_configurable` |

## The stream

An epoch is a continuous stretch of audio in one format. One epoch is open at a time:

```mermaid
sequenceDiagram
    participant S as server
    participant P as player
    Note over S,P: control connection, except the audio blocks
    S->>P: prepare
    P->>S: prepared, credit (or prepare_failed)
    S->>P: volume
    P->>S: volume_applied
    S->>P: start
    S-)P: audio blocks, within the credit
    P->>S: credit, playback_status …
    S->>P: end_of_stream
    P->>S: playback_status (ended)
    S->>P: stop or flush
    P->>S: stopped or flushed
    S->>P: prepare (next epoch)
```

- **Prepare.** The player opens its output in `format` and answers `prepared`, then a first `credit`: the bytes its
  buffer takes. A format it did not declare, or an output that does not open, gets `prepare_failed`, which closes the
  epoch.
- **Audio.** After `prepared`, the server sends blocks on the audio connection, possibly before `start`. Each block
  continues the epoch: `sequence` one more than the previous, from 0; `position` where the previous ended, from
  `start_position`; data no larger than `max_audio_payload`.
- **Credit.** `total_granted_bytes` counts audio data bytes on the wire, metadata excluded, since the start of the
  epoch: for Opus, the packets with their length prefixes. It never
  goes back, nor below what the server has sent. The server never sends past it. The player raises it by the bytes
  its output consumes.
- **Start.** The player fills its output and plays. `start`, `pause`, `resume` and `volume` apply only to the prepared
  current epoch.
- **End.** `end_of_stream` travels on the control connection and may arrive before the last blocks; no block may
  cross it. The player drains its output and reports `ended`.
- **Close.** The server closes every epoch with `stop` (answered by `stopped` with the final position) or `flush`
  (answered by `flushed`, the audio discarded). It sends the next `prepare` only after the answer, or after
  `prepare_failed`. Messages of an older epoch are dropped by both sides.

While an epoch is open, LuxPlayer sends `playback_status`, preceded by a `credit`, on every change of state and once
per heartbeat interval when the position has moved; otherwise it sends `clock_status` at that interval.

`buffering` is the state of an epoch started and filling its output, and of an epoch whose buffer ran empty while it
played: the player holds its output at the position the audio ran out at, and plays again once it holds what its
output needs to start, as at the start of the epoch, or once every block up to `end_of_stream` has come. A `start` or
`resume` meanwhile leaves it filling.

### Duration commands

`pause_for`, `skip` and `resume_at` carry a `command_id`, one more than the previous in the session in LuxDSP. The
player answers each with `control_result`: `applied` when installed, then `completed` (the pause is over, the
deadline came, the skip finished) or `superseded` (replaced by a later command, `stop` or `flush`, also before it was
installed, without `applied`); or `rejected` at once with `stale_command` (an id not above the last one of the same
epoch), `invalid_state` or `buffer_overflow`. LuxDSP keeps at most 64 commands outstanding. For Opus, `skip` and `pause_for` act on frames at
48 kHz, and the `advanced_units` of a `skip` counts frames at 48 kHz.

### Volume

Gains are Q16.16: 65 536 is unity. The neutral volume (0 to 100) places a level on a scale without units: the
music server's in `volume`, the player's device in `device_volume_changed`. A player following the music server
takes from the gains only 0, as mute, and otherwise sets its level from `neutral_volume`. With software volume the
player scales the samples, linear in dB from −60 dB at 0 to 0 dB at 100. The server converts the neutral volume of
`device_volume_changed` to the volume curve of the music server.

While its output is blocked, LuxPlayer keeps only the latest `volume` waiting: a single `volume_applied` answers it.

## Errors

| Situation | What happens |
|---|---|
| framing error: bad magic, unknown kind, length out of bounds, invalid JSON, unknown message, broken constraint, zero epoch or units, a connection closed inside a frame | the receiver closes the connection |
| 401 or 403 at the WebSocket upgrade | fatal for the player, as a `reject`; LuxPlayer reports it as `SessionRefused` |
| during the handshake | the server answers `reject`, then closes |
| after the handshake: a message of the wrong direction or session, one that breaks the epoch state, any frame from the player on the audio connection | the server closes the session, without `reject` |
| a message for an epoch or command no longer current | ignored |
| a player failure | `error`; `fatal` true ends the session. A failed epoch also gets `playback_status` `failed`, and the player still answers its `stop` or `flush` |

The `reject` codes of the handshake:

| Code | Cause |
|---|---|
| `invalid_player_id` | `player_id` breaks its rule |
| `duplicate_player_id` | the server holds a session for this id opened by another client: another logged-in device through the proxy, or the other side of the proxy |
| `identity_collision` | the MAC derived from the id belongs to another id. The MAC, under which LuxDSP presents the player to LMS and Roon, is the first 6 bytes of SHA-256(`luxhpa-player-v1:` + id), multicast bit cleared, locally administered bit set |
| `invalid_capabilities` | `capabilities` break their bounds |
| `invalid_audio_token` | unknown session, or wrong or used token |
| `handshake_timeout` | the first frame did not arrive in time |
| `server_busy` | the server is at its limit of players, or cannot take the audio connection |
| `protocol_violation` | any other invalid or unexpected first frame |
| `protocol_version_mismatch` | see [Version](#version) |

## Reconnection

A session outlives its connections for `grace_ms`, counted from when the server suspends it. The server suspends
the session once its connections are closed: at once when the player closes one, and when the player falls silent
after `timeout_ms` and the close of the connections, which waits up to another `timeout_ms` for a player that does
not answer it. A network that drops without closing the connections therefore starts the grace about 20 s later with
LuxDSP. A suspended session keeps its epoch and the blocks the player has not consumed, and the server applies the
commands of the music server to it. A `hello` with `resume` takes the session back within the grace; at its end the
server closes the session and the music server gets a stop.

A player that gives its session up, as LuxPlayer does when it stops, closes both connections with the WebSocket close
status 1001 (going away). The server then ends the session at once, and the music server is free to take the player from
another LuxDSP.

The player takes the link for dead after two `heartbeat_interval_ms` without a frame (4 s with LuxDSP) and connects
again at once, then after a pause that starts at 250 ms and doubles up to 2 s while `grace_ms` lasts, and up to 10 s
after it; the pause starts over once a session is ready. It goes on playing what it buffered meanwhile.
LuxPlayer gives up on 401 or 403 at the upgrade, as `SessionRefused`, and on a `reject`, except
`duplicate_player_id`, which it retries.

**Resume.** `hello` carries `resume` with the token of the last `welcome`, the open epoch, the first block not
received whole and the last credit granted:

- the server answers `welcome` with `resumed` true, the same `session`, the same `resume_token` and a new `audio_token`;
  the audio connection attaches as on a new session, and `session_ready` follows;
- the server answers `welcome` with `resumed` false and a new session when the token is unknown, the grace is over,
  the server restarted, or the figures do not match the session: an epoch the server never prepared, a block past
  the ones sent or before the ones it keeps, a credit below the one the server holds. The player closes its epoch and
  starts from the new session.

After `resumed` true each side states again what the other may have missed, and each takes a repeated message it
already holds as the same message:

| Server state | Player `resume` | After `session_ready` |
|---|---|---|
| output configuration sent, not answered | any | the server sends `set_output_config` again |
| `music_server_volume` sent | any | the server sends `music_server_volume` again |
| no open epoch | no epoch, or one the server closed | nothing |
| `stop` or `flush` sent, not answered | that epoch, or none | the server sends the `stop` or `flush` again; a player that already closed the epoch answers again with its `stopped` or `flushed` |
| `prepare` sent, `prepared` not received | another epoch, or none | the server sends `prepare` again |
| `prepare` sent, `prepared` not received | that epoch | the player sends `prepared` again |
| epoch prepared | that epoch | the player sends `prepared`, `credit` and `playback_status` again; the server takes the credit, sends the blocks again from `next_sequence`, then the transport state, `volume`, and `end_of_stream` if it sent it |

The server keeps the blocks sent and not consumed, at most the credit window. Commands of the music server during the
suspension change the state the server states again, not a sequence it replays: a stop, a skip or a seek that closed
the epoch makes the resume a `stop` or `flush` of the old epoch and a `prepare` of the new one. A `pause_for` or a `skip`
of the suspension leaves no state and is not sent; a `resume_at` leaves the epoch playing.

**Takeover.** A `hello` for a `player_id` whose session is live or suspended, from the same client (the same
logged-in device through the proxy, or the home network), takes it over: with `resume` the server suspends the
live session and resumes it; without `resume` it closes it and opens a new one. From another client the server
answers `duplicate_player_id`.

**Log.** `log_lines` of a player whose link is down stay in its bounded queue, counted in `dropped` when it overflows.
After a resume they follow the control traffic, never ahead of it; a batch the link has no room for is dropped and
counted.

## Discovery

A player without a server address finds LuxDSP on its network over UDP on port 8790, IPv4. It sends the datagram
`{"type":"discover"}`, UTF-8 JSON, to the broadcast address of each active IPv4 interface and to `255.255.255.255`.
LuxDSP answers the sender with one datagram:

| Field | Type | Meaning |
|---|---|---|
| `type` | string | `"luxdsp"` |
| `name` | string | the host name of the server |
| `protocol_version` | u32 | the version the server speaks |
| `address` | string? | the IP address the server listens on, when it listens on one; absent when it listens on every address |
| `port` | u16 | the HTTP port of the server |

The player connects to `ws://address:port/player/control`, with `address`, or the source of the answer when absent.
A datagram that is not JSON, or lacks these fields, is ignored. `LuxHPA.Protocol.Discovery` reads and writes both
datagrams, and `DiscoverySearch` sends the request and collects the answers for 1 s.
