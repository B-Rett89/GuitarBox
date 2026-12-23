# Boxes & speakers

Click a cabinet, then choose the model that fills all of its speaker positions. The list matches the cabinet diameter. Each box remembers its own speaker, low cut, high cut and level. Follow amp pairs Glass with Tweed, Crunch with 1960 and High Gain with Oversize. Save a rig with Boxes & speakers active to retain all six settings. Save under a new name for compatibility. Prior rigs load with Original cabinet selected.

## Listening

Listening/Speaker-swaps.wav uses the same reamped take with Crunch and the 1960 cabinet, no pedals, equal RMS, short fades. Each example lasts 3 seconds with a quarter-second gap. Original begins at 0 seconds, Vintage 30 at 3.25, Greenback at 6.5, Creamback at 9.75, G12T-75 at 13 and Blue at 16.25. Six-cabinets.wav compares the original boxes in menu order. Both use the [Marshall JVM 410H dataset](https://zenodo.org/records/7970723) by Štěpán Miklánek, Alec Wright, Vesa Välimäki and Jiří Schimmel under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).

## Calibration

The six original 44.1 kHz cabinet responses from [CabImpulse](https://github.com/DCisHurt/CabImpulse/tree/7b3c0352898f7bc429caadd5f53ee24a6862772a) are unchanged. See CabImpulse-LICENSE.txt. Celestion publishes response charts and power ratings for the five 12-inch models followed by three 10-inch models below.

- [Vintage 30](https://celestion.com/product/vintage-30/)
- [G12M Greenback](https://celestion.com/product/g12m-greenback/)
- [G12H-75 Creamback](https://celestion.com/product/g12h-75-creamback/)
- [G12T-75](https://celestion.com/product/g12t-75/)
- [Celestion Blue](https://celestion.com/product/celestion-blue/)
- [G10 Greenback](https://celestion.com/product/g10-greenback/)
- [G10 Gold](https://celestion.com/product/celestion-g10-gold/)
- [Ten 30](https://celestion.com/product/ten-30/)

For each chart, 750 points along the red trace were mapped from logarithmic frequency and dB axes. The Blue graph has an ambiguous impedance label. Its red dB trace was interpreted as the published frequency response. Each curve was level aligned over 100–5000 Hz, then compared with the same-diameter group mean. The differences were smoothed, limited to ±8 dB and tapered below 90 Hz and above 8 kHz. Minimum-phase filters were applied to the original cabinet responses offline. The app crossfades changes over 256 samples.

The original drivers are unidentified. The method approximates relative speaker color and retains some of the original driver. It cannot reproduce the exact loaded cabinet, cone breakup under heavy drive, sensitivity differences or thermal compression. Wattage is informational. The 34 impulse checks verify playback of the prepared profiles. Physical speaker swaps have not been independently measured.
