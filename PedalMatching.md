# GuitarBox Studio 0.8 | Ten pedal updates

The lower right Pedals menu switches processing without changing your rig. The default is 7 + 3 modeled. Use 7 matched to hear just the seven recording-based changes or v0.7 for the previous behavior. The original Big Muff calibration checkbox remains independent. The selector is session-wide and is not stored in .gbox presets.

Shift-click a matched pedal name or footswitch to turn it on and load the corresponding settings, including 100% Wet mix. This sets Delay to 120 BPM and changes the shared clock. Other pedals remain active. Save your custom settings first. For a controlled comparison, use one pedal at a time. A real hardware comparison requires the same input, settings and playback level.

## Recorded references and results

The numbers are level-normalized spectral errors in dB on held-out excerpts. Lower is better. The percentage describes the decrease in this error only. Each fit represents one control setting, and its correction carries across the knob range. Neither exact hardware identity nor perceptual equivalence is implied.

| Pedal | Hardware | GuitarBox reference settings, 0 to 100 | Before | After | Reduction |
|---|---|---|---:|---:|---:|
| Compressor | Flamma Analog Comp | Sustain 50, Attack 40, Tone 50, Level 50 | 2.538 | 1.962 | 22.7% |
| Overdrive | Ibanez Tube Screamer Mini | Drive 100, Tone 50, Level 50 | 4.827 | 3.317 | 31.3% |
| Tremolo | Mooer Trelicopter | Depth 80, Rate 43, Wave 50 | 5.307 | 3.205 | 39.6% |
| Chorus | BOSS CE-3 mono | Depth 100, Rate 59, EQ 65, Level 50 | 5.297 | 3.380 | 36.2% |
| Flanger | Mooer E-Lady | Depth 100, Rate 59, Resonance 50, Manual 40 | 5.368 | 4.727 | 11.9% |
| Delay | Line 6 DL4 digital delay | Feedback 60, Time 60, Level 50, Tone 50 | 3.653 | 2.133 | 41.6% |
| Reverb | Orange CR60 amplifier plate algorithm | Level 100, Time 45, Tone 60, Pre-delay 12 | 5.395 | 2.884 | 46.5% |

### Listen

Open the Listening folder. Each track starts with a hardware recording, followed at 4.35 seconds by the previous GuitarBox sound, then at 8.70 seconds by the new one. The isolated stages use the same note with no extra cabinet or amp. The hardware is a combo amp for the plate example, so it also colors the dry signal. Files 7, 11, 12, 13 and 14 correspond to Overdrive, Chorus, Flanger, Delay and Reverb. All are RMS-matched with short fades. They use the held-out middle-pickup sixth-string third-fret note.

### Method

Each pedal used six training examples and three held-out examples. EGFxSet training used neck pickup 6-0, 5-4, 4-7 and bridge 3-2, 2-10, 1-12. Tests used middle pickup 6-3, 3-8, 1-5. Clean examples were scaled by 0.25 before processing since source files were individually normalized. ToneTwist used separate five-second excerpts beginning at 2, 7, 12, 17, 22 and 27 seconds for fitting and 32, 37 and 42 seconds for evaluation. Those are within-session checks. They are not independent performers or sessions.

Six candidate stage strengths per effect were compared. Parameters were compressor detector sensitivity, overdrive input, tremolo swing, chorus delay excursion, flanger center time, delay return and plate return. The fitter tested no, half and full spectral correction with a 256-tap minimum-phase response from smoothed band-energy differences capped at 10 dB before level matching. Dynamics-only fits won for compressor and tremolo. The gain of each selected profile was normalized to the original training RMS. Validation used the actual C# processing sections with the shipped profile files.

Scores are RMS differences between log band-energy maps in 24 logarithmic bands from 75 Hz to 8.1 kHz. Each excerpt is normalized by total band energy. Windows are 4096 samples at 44.1 kHz with Hann weighting. Reference frames below -40 dB relative to peak frame energy are excluded. The metric does not independently establish transient, modulation phase, echo timing or noise-floor accuracy. Reverb is calibrated to the Orange plate recording, not every reverb mode. See validation8.csv for numbers. Benchmark mode 3 includes every pedal, high gain, amp correction and automatic IR. File and hardware I/O are excluded.

## Published behavior only

- Gate adapts its closing rate to fast stops and longer tails using a slow envelope compared with the instantaneous detector. Inspired by [ISP's discussion of adaptive release](https://www.isptechnologies.com/the-all-new-decimator-x-g-string-adaptive-noise-reduction-pedal). This is an independent algorithm.
- Octave Fuzz uses a smooth, closely balanced diode pair after the phase split, based on [Green Ringer circuit notes](https://generalguitargadgets.com/effects-projects/octave/dan-armstrong-green-ringer/). Use single notes to hear the doubled frequency.
- Crusher uses a fractional sample clock, 110 Hz to 44.1 kHz, and quantization from 1 to 24 bits. The [EHX Mainframe](https://www.ehx.com/products/mainframe/) specifies 110 Hz to 48 kHz. The app caps the clock at its own rate. Internal processing is floating point. Recording and playback remain 16-bit. Retained filter and mix controls differ from the hardware.

The [Azor noise gate](https://www.tone3000.com/tones/azor-clean-up-noise-gate-2388) and [EQD Tentacle](https://www.tone3000.com/tones/eqd-tentacle-analog-octave-up-low-esr-19089) are possible future capture sources. They were not downloaded or used for matching. No hardware error score is reported for these three effects.

## Attribution

[EGFxSet](https://zenodo.org/records/7044411) by Hegel Pedroza, Gerardo Meza and Iran R. Roman, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). See [equipment and recording details](https://egfxset.github.io/). The five listening files contain edited excerpts, with resampling, normalization, trimming and processing as described above.

[ToneTwist AFx](https://github.com/mcomunita/tonetwist-afx-dataset) by Marco Comunità. [Dry inputs](https://zenodo.org/records/10455730), [Flamma](https://zenodo.org/records/10794703), [Mooer Trelicopter](https://zenodo.org/records/10796416). NAM reference, V100_C050_E050 and D080_B050_S050. The effects datasets are [CC BY-NC 4.0](https://creativecommons.org/licenses/by-nc/4.0/). No ToneTwist recordings are included. The app uses numerical fit parameters. Review noncommercial terms and obtain appropriate permissions or replace these references before commercial use. No manufacturer endorsement is implied.
