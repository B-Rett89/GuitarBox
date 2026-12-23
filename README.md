# GuitarBox Studio

**Windows x64 · 0.13 preview · Standalone guitar amp and four-track recorder**

Play a guitar through a virtual pedalboard, swap speakers in a cabinet, or record a clean take and audition different rigs later. GuitarBox runs locally. You can try the whole signal chain with the included direct guitar recording before connecting an interface.

![GuitarBox with the Glass Clean amplifier, two rows of pedals and recording controls](Studio.png)

## Play your first sound

1. [Download the main branch ZIP](https://github.com/B-Rett89/GuitarBox/archive/refs/heads/main.zip) or clone this repository. Extract the entire folder to a writable location on Windows. Keep the DLL, artwork, WAV and Profiles folder beside the executable.
2. Open **GuitarBox.exe** or [build from source](#build-and-test). The included Windows build is unsigned. The base app uses .NET Framework and NAudio. Python is optional.
3. Start with your playback volume low. Select **Real DI / Marshall session**, choose an output device and press **PLAY**.
4. Choose **Studio clean**, **Chorus glass**, **Blues club**, **Tight lead** or **Ambient drift**. Click a pedal name or footswitch to toggle it.
5. Drag knobs vertically or use the wheel. Hold Shift for finer adjustments. Hover over a control to see what it does. Open **Amp view / Routing** to change the order of effects or their wet mix.
6. Click **Save rig** to write a `.gbox` preset. **Open rig** restores it. Use **Ctrl+Z** to undo and **Ctrl+Y** or **Ctrl+Shift+Z** to redo.

> Save your rig and export your mix before closing. Rig files remember amp settings, routing and pedal controls. With Boxes & speakers active, they also include the six cabinet setups. Track audio, sequencer patterns, device settings and undo history are session-only.

## Plug in a guitar

Connect your instrument to the interface's instrument input. Use headphones while setting up monitoring. Select a live **IN** source. With playback stopped, choose Windows Wave or an installed ASIO driver. Set the interface to **44.1 kHz**. ASIO uses the driver's first input and output channels and overrides the Windows device selections.

| Input choice | When to use it |
| --- | --- |
| Auto / mono or stereo | Follow the file header or channel count reported by the device. Mono is centered. Stereo preserves left and right through separate effect processing. |
| Mono / left input | A single guitar is plugged into input 1 of a stereo interface. |
| Mono / right input | A single guitar is plugged into input 2. |

Auto reads channel layout. It cannot tell whether a cable is plugged into a silent input. The upper teal input meter shows left and the lower gold meter shows right. If the input clips, reduce interface gain. Use **DI Trim** to adjust the signal feeding the rig and **Guitar Output** to balance it against backing tracks. Sustain a single note for the A440 tuner, which follows the left side in stereo. Hum filters and a low-level expander are available in the side panel.

## Build a rig

| Equipment | Choices |
| --- | --- |
| Amplifiers | Glass Clean, British Crunch, High Gain |
| Dynamics and gain | Gate, Compressor, Overdrive, Fuzz, Octave Fuzz |
| Modulation, time and digital | Tremolo, Chorus, Flanger, Delay, Reverb, Crusher |
| Boxes | Tweed 1×12, Blackface 4×10, Damien 2×12, 1960 4×12, Oversize 4×12, Tangerine 4×12 |
| 12-inch speakers | Vintage 30, G12M Greenback, G12H-75 Creamback, G12T-75, Blue |
| 10-inch speakers | G10 Greenback, G10 Gold, Ten 30 |

![Cabinet chooser with a Greenback fitted to the 1960 box](Speakers.png)

Open **Boxes & speakers / Edit**, click a cabinet, then select a speaker. One model fills all matching slots. **Original cabinet** restores the recorded response. **Follow amp** pairs Glass with Tweed, Crunch with 1960 and High Gain with Oversize. Low cut, high cut and level are stored for each box. The speaker menu also offers cabinet bypass, legacy impulse responses and a custom WAV loader. Custom impulses use the first 2,048 samples after mono conversion at 44.1 kHz.

Try [the same performance through six cabinets](Listening/Six-cabinets.wav) or [speaker swaps in one cabinet](Listening/Speaker-swaps.wav). Each example lasts three seconds with a quarter-second gap. See [Cabinets](Cabinets.md) for the order and measurement method.

### Recording and reamping

1. Choose **Rec / Clean DI** for an unprocessed guitar take or **Rec / Processed** to print the current tone. Select file only or file plus one of four tracks.
2. Press **RECORD**, choose WAV or MP3, then **Finish Take**. Use WAV for reamping. Track assignment replaces the in-memory clip. The guitar take excludes backing tracks, drums and click.
3. To reamp, open your clean take with **Loop WAV**. Use mono or stereo 16-bit PCM at 44.1 kHz, up to 20 minutes. Press **PLAY** to experiment. Stop, select processed recording and record to a different filename. Stop manually at the end of the desired pass.
4. To overdub, choose a fresh track and start recording from stopped. Hardware latency is not automatically compensated.

### Tracks, drums and automation

Open **Tracks + sequencer**. Load WAV, AIFF or MP3 clips up to ten minutes each. Drag across a waveform and choose **Keep** or **Cut**. Both channels stay aligned. Use mute, level, 10 ms start offsets and pan to place each clip. Pan acts as balance on stereo tracks.

Set the BPM and enable **Drums** for the 16-step kick, snare and hat pattern. Each step is a sixteenth note. Choose an FX boost pedal, leave its footswitch off and mark the orange steps where it should engage. The click follows the tempo.

Select **Tracks only** and use **Export mix** for a WAV containing the tracks and enabled drums. Record your guitar onto a track first. The mix runs to the end of the longest track, or one drum bar without tracks. Stereo or panned clips produce stereo output. Centered mono clips produce mono output.

Undo and redo cover rig changes, speaker selection, track edits, clip replacement, mix controls and sequencer changes. Up to 64 edits are held in memory, fewer for large clips. Rapid changes may group together. Undo does not remove or restore files on disk.

### MIDI foot control

| Message | Action |
| --- | --- |
| CC 20–30 | Toggle pedals in physical order at values of 64 or higher. Use momentary buttons. |
| CC 7 | Guitar output |
| CC 64 / CC 65 | Toggle playback / recording |
| Program changes 0–4 | Recall the five factory rigs |

### Optional offline VST3 processing

The portable Python environment is excluded from this repository. To enable the helper, install 64-bit Python 3.12 and run these commands from the repository root in PowerShell.

```powershell
py -3.12 -m venv host
.\host\Scripts\python.exe -m pip install pedalboard==0.9.26 numpy==2.5.5
```

Stop playback. On a loaded track choose **VST3**, select a trusted 64-bit Windows stereo effect and close its editor to render. For bundles, select the module in `Contents\x86_64-win`. Plugins execute native code under your account. Rendering replaces the in-memory clip. The helper supports offline effects only. Live inserts, instruments and plugin-state recall are unavailable. A built-in gain test verified stereo transport. Third-party plugins and the optional environment setup need independent testing.

## Build and test

Fork the repository on GitHub and clone your fork. Open PowerShell at the project root on Windows x64 with .NET Framework 4.x and its C# compiler installed. The build script uses the included NAudio 1.10 DLL. Close the running app before rebuilding.

```powershell
.\build.ps1
.\GuitarBox.exe
```

For the automated checks, run the following from the project root. Use an empty scratch directory because the tests write WAVs, screenshots and reports.

```powershell
$testDir = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
Start-Process -FilePath (Resolve-Path .\GuitarBox.exe).Path -ArgumentList '--test' -WorkingDirectory $testDir.FullName -Wait
Get-Content (Join-Path $testDir.FullName result.txt)
Get-Content (Join-Path $testDir.FullName test13.txt)
Get-Content (Join-Path $testDir.FullName cabtest.txt)
```

A duration in result.txt indicates completion. An exception indicates a failure. The suite exercises channel separation, mono overrides, clean and processed recording, resampling, stereo export, editing, history, preset recall and all 34 box/speaker combinations. Live guitar capture, physical ASIO devices and MIDI controllers still need hardware testing.

The Windows Forms UI, DSP, file handling and tests live in [GuitarBox.cs](GuitarBox.cs). The [Python helper](render.py) handles offline plugins. For a contribution, describe the change, include reproduction steps and report the tests you ran. For audio issues, include the driver, channel mode, amp, pedals and box. Please avoid uploading private recordings or unlicensed samples.

## Development and AI credit

**Project direction and feature decisions** by [B-Rett89](https://github.com/B-Rett89). **AI-assisted development** with OpenAI ChatGPT and Codex contributed to the C# implementation, audio processing, interface design, research, calibration tools, tests and documentation. The equipment illustrations were generated with OpenAI image tools. GuitarBox runs locally without an AI account or API key.

The models use a combination of circuit approximations, measured responses and published behavior. Speaker swaps use differences between published response curves. They do not establish an exact match to physical hardware. Brand names identify references and do not imply endorsement.

## Credits and reuse

- [Amplifier controls](Amplifiers.md), [pedal controls](Pedals.md) and [circuit notes](Circuits.md) explain the models.
- [Calibration](Calibration.md) credits the Marshall JVM 410H dataset by Štěpán Miklánek, Alec Wright, Vesa Välimäki and Jiří Schimmel under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The demo DI is a converted excerpt. Comparison clips are edited, processed and level-matched.
- [Pedal matching](PedalMatching.md) credits EGFxSet by Hegel Pedroza, Gerardo Meza and Iran R. Roman under CC BY 4.0. It also documents Marco Comunità's ToneTwist AFx references under CC BY-NC 4.0. No ToneTwist recordings are included. Review the reference terms before commercial use.
- [NAudio](NAudio-License.txt), [TONE3000](TONE3000-LICENSE.txt) and [CabImpulse](CabImpulse-LICENSE.txt) have separate notices. [Speaker notes](Cabinets.md) link the Celestion charts.

This public repository is available to view and fork on GitHub. No blanket software license has been selected for the original project. Third-party material retains its own terms.
