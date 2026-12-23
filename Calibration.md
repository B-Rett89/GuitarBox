# GuitarBox 0.7 | Capture calibration

## Play the comparison

Extract the entire ZIP. Start with low Guitar Output. Real DI / Marshall session plays a 20-second guitar input from the Marshall JVM410H research dataset. Choose Play and switch Amp Calibration while keeping Speaker unchanged. No microphone or guitar is needed for this source. Stop before changing inputs.

- Circuit only keeps the v0.6 head. To recover the previous entire signal path, also choose Stock cabinet and uncheck Big Muff calibration.
- Deluxe / JCM / 5153 is the default. It applies a separate NAM-derived correction to each of the three voices. This is a fitted response, not a live neural model.
- Deluxe / JVM / HT-1 keeps the Deluxe clean reference and uses paired hardware recordings for British crunch and high gain. The JVM410H and HT-1 are additional references with their own sound. They are different amps from the JCM800 and EVH heads.
- Big Muff calibration applies only when Fuzz is active. Switch it off to compare.
- Auto IR by amp selects Eminence, Celestion and Mesa, respectively. Each IR is separately selectable. Stock cabinet restores the circuit build's simulated speaker. Cabinet off omits speaker processing. External WAV loading remains available.

These controls are global for the open session. They are independent of rig files. Changing capture profiles can change loudness. Four profiles selected +12 dB of internal drive in the calibration search. Start at 0 dB DI Trim. If the amp distorts too soon, turn DI Trim down. The recording input is unaffected by Trim.

## What was compared

The spoken names below identify the references, not exact hardware certifications. These are original simulations with measured corrections. No reference hardware was connected locally.

| Reference | Host and setting | Before | After |
|---|---|---:|---:|
| Deluxe NAM | Glass clean, Volume 3 | 8.82 | 7.24 |
| JCM NAM | British crunch, Preamp 3.8 | 11.43 | 4.63 |
| 5153 NAM | High gain, Gain 5.5 | 9.51 | 4.87 |
| Blackstar HT-1 hardware | High gain, Gain 5.5 | 8.63 | 4.12 |
| Big Muff hardware | Fuzz in isolation, Sustain 5 | 8.84 | 4.40 |
| Marshall JVM410H speaker out | British crunch, Preamp 5 | 17.16 | 10.24 |

Values are held-out RMS differences in dB between level-normalized time-frequency energy maps. Lower is closer under this metric. Each map uses 4096-sample nonoverlapping Hann windows, 24 log bands from 75 to 8100 Hz, and a silence mask based on the reference. The scores do not assess phase, touch, latency, listening preference, or exact circuit equivalence. They exclude cabinet convolution. The JVM still has the largest residual. Other settings can deviate more. The 10 remaining pedals retain the v0.6 models.

## Calibration method

All clips were converted to mono 44.1 kHz for fitting. The NAM references were rendered offline with a NumPy implementation of their causal WaveNet layers at 48 kHz, selecting the largest submodel where applicable. These are proxy targets. No independent NAM runtime parity test was performed. The profiles assume centered EQ, clean spring mix off and no extra pedals. For each target, the circuit rendered the same DI at -12, -6, 0, +6 and +12 dB. A smoothed correction capped at +/-14 dB was converted to a 384-tap minimum-phase FIR, then scaled to retain the uncorrected training RMS. Choice minimized training spectral error with a 0.025 penalty per dB of absolute drive adjustment. The engine runs the selected drive and filter around the existing nonlinear stage. Profile matching is confined to a single operating point per target.

For the three NAM profiles, the training DIs used 1-6 seconds each of Pluck, Brit and Metalcore. Testing used 1-7 seconds of Fast Thrash. For the HT-1 and Muff, the first 40 seconds of each published test pair were used for fitting, the next 20 for evaluation. For Marshall, B5_M5_T5_G5 input and speaker-out WAVs were paired at 5-25 and 85-105 seconds for fitting and 177-197 for evaluation. The first 4096 evaluation samples were discarded. These are internal splits, not a published benchmark. Hardware tests use separate excerpts of the same sessions. An independent run through the compiled C# stages agreed with the offline filtered evaluation audio to within 0.000001 absolute sample amplitude.

Cabinet responses are TONE3000 library IRs converted to 44.1 kHz, shortened to 896 taps, tapered at the end and normalized in the 120-3000 Hz band. The library does not document the exact speakers, measurement chain, mic position or matching amplifier revisions. The choice of cabinet pairing is an engineering choice, not a verified reproduction of the source rigs.

## Listening files delivered alongside the app

- JVM-reference-comparison.wav uses the same Celestion IR on the recorded Marshall speaker out, uncorrected British crunch and JVM-calibrated British crunch, in that order. Each segment lasts 5 seconds with a 0.375-second gap. This is the direct hardware comparison.
- Real-DI-comparison.wav plays Glass, British and High Gain in pairs. Within each pair, circuit first then corrected. References are Deluxe, JVM and HT-1. The same cabinet is used within each pair. These are processed guitar recordings. Both comparisons use the Marshall DI excerpt starting at 177.25 seconds. Excerpts are faded and RMS-matched for comparison.

## Sources and credits

- [Marshall JVM 410H Dataset](https://doi.org/10.5281/zenodo.7970723), Štěpán Miklánek, Alec Wright, Vesa Välimäki and Jiří Schimmel. [Creative Commons Attribution 4.0](https://creativecommons.org/licenses/by/4.0/). The included Marshall-DI.wav is a 20-second excerpt converted to 16-bit PCM. The comparison WAVs are edited, filtered, reamped and level-matched excerpts as described above. No endorsement is implied.
- [Alec Wright, Automated Guitar Amp Modelling](https://github.com/Alec-Wright/Automated-GuitarAmpModelling/tree/master/Data/test). HT-1 and Big Muff input/target pairs used for analysis. The original recordings and trained models from this repository are not included.
- [TONE3000 library](https://github.com/tone-3000/neural-amp-modeler-wasm/tree/main/library). Models deluxe.nam, jcm.nam and 5153.nam. IRs eminence.wav, celestion.wav and mesa.wav. Guitar inputs Pluck, Brit, Metalcore and Fast Thrash. Library credits @pippress for 5153 and Fast Thrash. See TONE3000-LICENSE.txt. Only the processed IRs and numerical correction profiles are included.
- [Neural Amp Modeler Core](https://github.com/sdatkinson/NeuralAmpModelerCore/tree/main/NAM/wavenet) consulted for model structure and weight order.

See results.csv for held-out scores and benchmark.txt for local DSP timing with calibration and auto IR active. Circuits.md describes the earlier circuit baseline.
