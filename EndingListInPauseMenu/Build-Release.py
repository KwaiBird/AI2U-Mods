"""Build, verify and package public version 1.0 from a clean checkout."""
import argparse
import hashlib
import json
import os
import pathlib
import runpy
import subprocess
import sys
import zipfile


def sha(data):
    return hashlib.sha256(data).hexdigest()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--output', type=pathlib.Path, required=True)
    parser.add_argument('--game-root', type=pathlib.Path, required=True)
    args = parser.parse_args()
    source = pathlib.Path(__file__).resolve().parent
    repository = source.parent
    git = ['git', '-c', 'safe.directory=' + repository.as_posix(), '-C', str(repository)]
    commit = subprocess.check_output(git + ['rev-parse', 'HEAD'], text=True).strip()
    if subprocess.check_output(git + ['status', '--porcelain'], text=True).strip():
        raise ValueError('Release source must be committed and clean')
    game_root = args.game_root.resolve()
    if not (game_root / 'AI2U - With you til the end_Data/Managed/Assembly-CSharp.dll').is_file():
        raise ValueError('--game-root must point to the Game folder containing AI2U')
    environment = dict(os.environ, DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    commands = [
        ['dotnet', 'build', 'EndingListInPauseMenu/AI2U.EndingListInPauseMenu.csproj', '-c', 'Release',
         '-p:UseSharedCompilation=false', '-p:GameRoot=' + str(game_root)],
        ['pwsh', '-NoProfile', '-File', 'EndingListInPauseMenu/Verify-Offline.ps1', '-GameRoot', str(game_root)],
        ['dotnet', 'build', 'EndingListInPauseMenu/Checks/Checks.csproj', '-c', 'Release',
         '-p:UseSharedCompilation=false', '-p:GameRoot=' + str(game_root)],
        ['dotnet', 'exec', 'EndingListInPauseMenu/Checks/bin/Release/net10.0/AI2U.EndingListInPauseMenu.OfflineChecks.dll',
         'EndingListInPauseMenu/Localization'],
    ]
    for number, command in enumerate(commands, 1):
        print(f'[{number}/{len(commands)}] {command[0]}: starting', flush=True)
        subprocess.run(command, cwd=repository, env=environment, check=True)
        print(f'[{number}/{len(commands)}] passed', flush=True)
    if subprocess.check_output(git + ['status', '--porcelain'], text=True).strip():
        raise ValueError('Source changed during build/checks')
    if subprocess.check_output(git + ['rev-parse', 'HEAD'], text=True).strip() != commit:
        raise ValueError('Source commit changed during build/checks')
    checks = runpy.run_path(str(source / 'Verify-Package.py'))
    checks['verify'](source / 'Localization')
    build = source / 'bin/Release/netstandard2.1'
    checks['verify'](build / 'AI2U.EndingListInPauseMenu/Localization')
    payload = {'BepInEx/plugins/AI2U.EndingListInPauseMenu.dll': (build / 'AI2U.EndingListInPauseMenu.dll').read_bytes()}
    for language in checks['LANGUAGES']:
        name = language + '.json'
        raw = (source / 'Localization' / name).read_bytes()
        if raw != (build / 'AI2U.EndingListInPauseMenu/Localization' / name).read_bytes():
            raise ValueError('Stale localization output: ' + name)
        payload['BepInEx/plugins/AI2U.EndingListInPauseMenu/Localization/' + name] = raw
    for name in ('README.md', 'README_EN.md', 'LICENSE.txt', 'NOTICE.txt', 'CHANGELOG.md'):
        payload[name] = (source / name).read_bytes()
    if sha(payload['LICENSE.txt']) != 'ffcca38841adb694b6f380647e15f17c446a4d1656fed51a1e2041d064c94cc8':
        raise ValueError('License text changed')
    payload['RELEASE_INFO.json'] = (json.dumps({'name': 'AI2U Ending List in Pause Menu',
        'version': '1.0', 'pluginVersion': '1.0.0', 'sourceCommit': commit,
        'pluginId': 'ai2u.endinglistinpausemenu', 'configFile': 'BepInEx/config/ai2u.endinglistinpausemenu.json',
        'dllSha256': sha(payload['BepInEx/plugins/AI2U.EndingListInPauseMenu.dll'])}, indent=2) + '\n').encode()
    payload['SHA256SUMS.txt'] = ''.join(sha(raw) + '  ' + name + '\n' for name, raw in sorted(payload.items())).encode()
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    archive = output / 'AI2U.EndingListInPauseMenu-1.0.zip'
    with zipfile.ZipFile(archive, 'x', compression=zipfile.ZIP_DEFLATED) as package:
        for name, raw in sorted(payload.items()):
            package.writestr(name, raw)
    with zipfile.ZipFile(archive) as package:
        if len(package.namelist()) != len(payload) or set(package.namelist()) != set(payload):
            raise ValueError('Unexpected ZIP entries')
        for name, raw in payload.items():
            if package.read(name) != raw:
                raise ValueError('ZIP contents differ: ' + name)
    checksum = sha(archive.read_bytes())
    (output / (archive.name + '.sha256')).write_text(checksum + '  ' + archive.name + '\n', encoding='ascii')
    print(json.dumps({'archive': str(archive), 'sha256': checksum, 'files': len(payload), 'sourceCommit': commit}, indent=2))


if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        print(str(error), file=sys.stderr)
        sys.exit(1)
