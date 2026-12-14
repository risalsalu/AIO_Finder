from pathlib import Path
import hashlib
import shutil
import zipfile

root = Path(__file__).resolve().parents[1]
source = root / 'mobile'
out = root / 'output/native-android'
out.mkdir(parents=True, exist_ok=True)
apk = out / 'AIO-LeadFlow-2.0.2.apk'
shutil.copy2(source / 'build/app/outputs/flutter-apk/app-release.apk', apk)
digest = hashlib.sha256(apk.read_bytes()).hexdigest()
apk.with_suffix('.apk.sha256').write_text(f'{digest}  {apk.name}\n', encoding='utf-8')
excluded_dirs = {'.dart_tool', 'build', '.gradle', '.idea', '.git', '.cxx', 'ephemeral'}
excluded_files = {'key.properties', 'local.properties', '.flutter-plugins-dependencies', 'GeneratedPluginRegistrant.java'}
archive = out / 'AIO-LeadFlow-Flutter-Source-2.0.2.zip'
with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED) as z:
    for path in sorted(source.rglob('*')):
        rel = path.relative_to(source)
        if not path.is_file() or excluded_dirs.intersection(rel.parts):
            continue
        if path.name in excluded_files or path.suffix in {'.jks', '.keystore', '.iml', '.log'}:
            continue
        z.write(path, Path('mobile') / rel)
    z.write(root / 'LEADFLOW_QUICK_CALL_RELEASE.md', 'LEADFLOW_QUICK_CALL_RELEASE.md')
with zipfile.ZipFile(archive) as z:
    assert not any(Path(n).name in excluded_files or n.endswith(('.jks', '.keystore')) for n in z.namelist())
print(f'APK: {apk.stat().st_size:,} bytes; SHA256 {digest}')
print(f'Source archive: {archive.stat().st_size:,} bytes')
