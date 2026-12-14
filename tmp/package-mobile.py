from pathlib import Path
import hashlib, zipfile
root=Path('mobile')
out=Path('output/android')
out.mkdir(parents=True,exist_ok=True)
apk=out/'AIO-Finder-1.0.0.apk'
apk.write_bytes((root/'build/app/outputs/flutter-apk/app-release.apk').read_bytes())
(apk.with_suffix('.apk.sha256')).write_text(hashlib.sha256(apk.read_bytes()).hexdigest()+'  '+apk.name+'\n')
excluded={'.dart_tool','build','.gradle','.idea','.git'}
with zipfile.ZipFile(out/'AIO-Finder-Flutter-Source.zip','w',zipfile.ZIP_DEFLATED) as z:
    for file in root.rglob('*'):
        if not file.is_file() or any(p in excluded for p in file.relative_to(root).parts): continue
        if file.name in {'key.properties','local.properties','.flutter-plugins-dependencies'} or file.suffix in {'.jks','.keystore'}: continue
        z.write(file,Path('aio-finder-mobile')/file.relative_to(root))
print('Prepared signed APK, SHA256 checksum and source archive without credentials or signing keys.')
