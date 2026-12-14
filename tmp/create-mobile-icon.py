from pathlib import Path
from PIL import Image, ImageDraw
root=Path('mobile/android/app/src/main/res')
for density,size in [('mdpi',48),('hdpi',72),('xhdpi',96),('xxhdpi',144),('xxxhdpi',192)]:
    scale=4
    im=Image.new('RGB',(size*scale,size*scale),'#173f38')
    d=ImageDraw.Draw(im)
    def pts(values): return [(int(x*size*scale/64),int(y*size*scale/64)) for x,y in values]
    d.polygon(pts([(12,48),(27,15),(36,15),(51,48),(40,48),(36,39),(26,39),(22,48)]),fill='#faf8f2')
    d.polygon(pts([(29,31),(34,31),(31.5,24)]),fill='#173f38')
    d.ellipse(tuple(int(x*size*scale/64) for x in [45,10,55,20]),fill='#d9ad68')
    im.resize((size,size),Image.Resampling.LANCZOS).save(root/f'mipmap-{density}'/'ic_launcher.png')
for dirname in ['drawable','drawable-v21']:
    (root/dirname/'launch_background.xml').write_text('<?xml version="1.0" encoding="utf-8"?><layer-list xmlns:android="http://schemas.android.com/apk/res/android"><item android:drawable="@android:color/black"/><item><bitmap android:gravity="center" android:src="@mipmap/ic_launcher"/></item></layer-list>')
