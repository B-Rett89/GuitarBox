import sys
from pedalboard import load_plugin, Gain
from pedalboard.io import AudioFile
import numpy as np

plugin, source, dest = sys.argv[1:]
effect = Gain(gain_db=-6) if plugin == 'test' else load_plugin(plugin)
if plugin != 'test':
    effect.show_editor()
with AudioFile(source) as f:
    rate = f.samplerate
    data = f.read(f.frames)
wet = effect(data if data.shape[0]==2 else np.repeat(data,2,axis=0), rate)
with AudioFile(dest,'w',rate,wet.shape[0]) as out:
    out.write(wet)

