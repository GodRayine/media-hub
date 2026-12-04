#!/usr/bin/env python3
"""Fail before starting the host when documented native libraries are absent."""
import ctypes, sys

libraries = {
    'libX11.so.6': 'libx11-6', 'libICE.so.6': 'libice6', 'libSM.so.6': 'libsm6',
    'libfontconfig.so.1': 'libfontconfig1', 'libvlc.so': 'libvlc-dev',
    'libvlccore.so.9': 'libvlccore9', 'libpulse.so.0': 'libpulse0',
    'libicuuc.so.76': 'libicu76', 'libssl.so.3': 'libssl3t64',
}
missing = []
for library, package in libraries.items():
    try: ctypes.CDLL(library)
    except OSError: missing.append(package)
if missing:
    print('Media Hub: отсутствуют системные зависимости Debian13: '+', '.join(sorted(set(missing))), file=sys.stderr)
    print('Установите пакеты из LINUX-README.txt; профиль и Media не изменены.', file=sys.stderr)
    sys.exit(3)
