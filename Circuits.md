# GuitarBox 0.6 | What changed in the signal path

## Set up a repeatable listening test

Connect the guitar to an instrument input and leave room for hard picking at the interface. A red CLIP warning is a reason to turn down the interface. Start DI Trim at 0 dB, lower Guitar Output, then use Trim to set how hard the guitar drives the rig. Trim spans -18 to +18 dB. The raw DI meter and clean recording are upstream of Trim. Trim persists across preset switches within a session.

Record one clean WAV with a few single notes, chords, palm mutes and long decays. Use Loop WAV and the same file for every comparison. Switch off all effects first. Match playback volume after the amp with Guitar Output. Use the same measured cabinet impulse when comparing amp heads. If that reference already includes a speaker and microphone, compare to an equivalent speaker chain and avoid double filtering.

## Amplifier design

All three use static plate load lines derived from the [12AX7 model in Macak and Schimmel](https://www.dafx.de/paper-archive/2010/DAFx10_P12.pdf). Tables solve plate current at 300 V with a 100 kOhm plate load. Stage-specific bias resistors set the operating points. The 10 kOhm cold stage includes unbypassed cathode feedback. RC histories between stages block DC and shape bass and treble. The nonlinear sections use linear interpolation at 176.4 kHz followed by a fourth-order low-pass decimator. Supply compression, phase splitting, power valves, transformer and speakers are simplified behavioral models. The stock cabinet uses resonant filters for each voice. It is not a recorded cabinet IR.

| Voice | Basis | What the software implements |
|---|---|---|
| Glass clean | [Twin Reverb service schematic](https://www.thetubestore.com/lib/thetubestore/schematics/Fender/Fender-65-Twin-Reverb-Reissue-Schematic.pdf) and [AB763 family](https://robrobinette.com/images/Guitar/Deluxe_Models/AB763_Deluxe_Reverb_Annotated_Schematic.pdf) | First tube stage into a loaded passive tone stack, volume-dependent bright path and recovery stage. Spring-style delay network and smoothed tremolo approximate the wet path. |
| British crunch | [Marshall 2203 drawing](https://schematicheaven.net/marshallamps/jcm800_lead_mstvol_100w_2203.pdf) and [related 2204 annotated drawing](https://robrobinette.com/images/Guitar/Marshall/JCM800_Schematic_DIYLC.pdf) | Input selection, treble peaking, cold clipper, hot recovery, low-impedance follower approximation, passive controls, master and presence. |
| High gain | [EVH 50 W drawing](https://www.thetubestore.com/lib/thetubestore/schematics/Fender/Fender-EVH-50W.pdf) and [50S control reference](https://www.evhgear.com/gear/amplifiers/head/5150iii-50s-6l6-head/2253070000) | Five cascaded gain stages, frequency-dependent interstage attenuation, post-gain tone stack, presence and resonance. Uses the British stack as a proxy. The cited 50 W drawing does not establish exact 50S component values. |

The tone networks use a seven-node conductance matrix with trapezoidal capacitor equivalents. The clean approximation uses a 100 kOhm slope resistor and 250 pF, 100 nF, 47 nF caps. The other voices use 33 kOhm, 470 pF and two 22 nF caps. Pot loading and tapers interact. At centered controls the clean stack attenuates 500 Hz by 24.78 dB and 3 kHz by 11.82 dB before makeup gain.

## Pedal design

These are original implementations. Digital and proprietary processors are approximated from documented behavior. Component values and transfer curves are nominal. See Pedals.md for knob functions.

| Pedal and reference | Implementation |
|---|---|
| [Noise gate](https://www.boss.info/global/products/ns-1x/support/) | Filtered detector, distinct opening and closing thresholds, 12 ms hold and variable release. No proprietary MDP algorithm. |
| [Compressor](https://www.boss.info/ca/products/cs-3/accessories/) | Frequency-weighted envelope, attack and release smoothing, gain reduction, makeup, tone and level. |
| [Overdrive](https://electrosmash.com/posts/tube-screamer-analysis/) | 4.7 kOhm and 47 nF feedback corner near 720 Hz, variable 51-551 kOhm feedback path, nonlinear antiparallel diode current lookup and tone stage. |
| [Fuzz](https://electrosmash.com/posts/big-muff-pi-analysis/) | Input booster, two filtered diode feedback stages, low-pass and high-pass blend for the scooped tone and output recovery. |
| [Octave fuzz](https://generalguitargadgets.com/effects-projects/octave/dan-armstrong-green-ringer/) | Two opposite-polarity paths with slightly different diode thresholds, rectification, DC removal and dry blend. |
| [Tremolo](https://www.boss.info/global/products/tr-2/) | Smoothed triangle-to-square modulation drives the gain cell. |
| [Chorus](https://www.boss.info/global/products/ch-1/) | Band-limited fractional delay with changing read position, wet EQ and reconstruction filter. Mono. |
| [Flanger](https://www.boss.info/us/products/bf-3/) | Short moving delay, filtered nonlinear feedback and manual sweep center. |
| [Delay](https://www.boss.info/global/products/dd-3T/) | Tempo divisions, finite-resolution storage, filtered repeats and saturating feedback. |
| [Reverb](https://www.boss.info/us/products/rv-6/specifications/) | Pre-delay, four parallel damped combs with individual decay gains and four serial all-pass diffusers. [Algorithm background](https://www.dsprelated.com/freebooks/pasp/Artificial_Reverberation.html). |
| [Crusher](https://www.meris.us/wp-content/uploads/2017/03/Meris_OttobitJr_Manual_v3.pdf) | Sample hold, bit-depth quantization and a four-stage low-pass approximation with feedback. |

## Verification and remaining limits

Run GuitarBox.exe --test in an empty folder. It renders synthetic notes and checks all 22 amplifier controls and 51 pedal knobs, preset recall, recording paths and other app functions. The audio checks compare outputs at different control positions. They do not establish a perceptual match to hardware.

The test produces network.csv. Run host/python.exe with validate.py as its script from that test folder using absolute paths to the bundled interpreter and script. The independent complex-frequency calculation checks three models, five EQ settings and six frequencies. The largest deviation from the assumed analog networks was 0.0316 dB across 90 samples. After bilinear frequency correction it was 0.00016 dB or less. The calculation validates the modeled network only.

See validation.csv and benchmark.txt for the measured run. Modes 0-2 are the three voices and mode 3 is high gain with all pedals enabled. Each was warmed up and timed over 1,000 synthetic blocks of 128 frames. This excludes physical I/O, custom impulse files, recording, plugins and end-to-end driver latency.

No matched hardware captures were available. Pickup loading, individual component tolerances, actual cabinets, microphones, transformer saturation, power supply details, and proprietary digital firmware remain sources of difference. For a closer match, the most useful references are paired clean DI and hardware reamp WAVs, with exact control positions, amp revision, interface levels, cabinet and microphone documented.
