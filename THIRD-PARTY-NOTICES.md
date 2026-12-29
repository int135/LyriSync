# Third-party notices

## CMU Pronouncing Dictionary

`src/LyriSync.Core/data/cmudict.dict` is embedded into LyriSync.Core as a resource for
converting ARPAbet pronunciations to IPA and for linking heuristics.

Source: <https://github.com/cmusphinx/cmudict>

```text
Copyright (C) 1993-2015 Carnegie Mellon University. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions
are met:

1. Redistributions of source code must retain the above copyright
   notice, this list of conditions and the following disclaimer.
   The contents of this file are deemed to be source code.

2. Redistributions in binary form must reproduce the above copyright
   notice, this list of conditions and the following disclaimer in
   the documentation and/or other materials provided with the
   distribution.

This work was supported in part by funding from the Defense Advanced
Research Projects Agency, the Office of Naval Research and the National
Science Foundation of the United States of America, and by member
companies of the Carnegie Mellon Sphinx Speech Consortium. We acknowledge
the contributions of many volunteers to the expansion and improvement of
this dictionary.

THIS SOFTWARE IS PROVIDED BY CARNEGIE MELLON UNIVERSITY ``AS IS'' AND
ANY EXPRESSED OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO,
THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR
PURPOSE ARE DISCLAIMED.  IN NO EVENT SHALL CARNEGIE MELLON UNIVERSITY
NOR ITS EMPLOYEES BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## Research references

The following open-source projects were read during reverse-engineering research.
Their code is not linked into the shipped application; the final implementation uses
the public Windows SMTC API, QQ Music's own command-line channel and an original
read-only QRC memory reader.

- `zhuzh3378/qqmusic-smtc-seek` — documented that QQ Music's SMTC seek is not
  implemented, described the integer-second `/seekto` command semantics and the
  `/playcontrol`, `/forward`, `/rewind` command family.
  <https://github.com/zhuzh3378/qqmusic-smtc-seek>
- `TLittlePrince/qrcDecrypt` — public reference for the QRC Triple-DES + zlib
  payload format used by QQ Music's lyric downloads.
  <https://github.com/TLittlePrince/qrcDecrypt>
- `L-1124/QQMusicApi` — QRC Triple-DES reference and QQ Music API notes.
  <https://github.com/L-1124/QQMusicApi>
- `cmusphinx/cmudict` — the pronunciation dictionary bundled with this project.
  <https://github.com/cmusphinx/cmudict>

## QRC local-cache crypto

`src/LyriSync.Core/DesHelper.cs` is the custom DES / Triple-DES helper from
`WXRIW/QQMusicDecoder` (commit `0837a3a1281e58f6db3e3e1dcb1d5441fb0ac268`), used to
decrypt local `QQMusicLyricNew` QRC cache files after their QMC1 XOR layer has been removed.

Source: <https://github.com/WXRIW/QQMusicDecoder>

```text
MIT License

Copyright (c) 2023 WXRIW

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

The QMC1 fixed XOR mask and the local-QRC decryption order (QMC1 XOR → strip 11-byte
decoded prefix → Triple-DES → zlib) were cross-checked against:

- `chenmozhijin/LDDC` (`LDDC/core/decryptor/qmc1.py`, `tripledes.py`, GPL-3.0-only; used as
  a protocol reference only, not linked) — <https://github.com/chenmozhijin/LDDC>
- `jixunmoe/qmc-decode` (original QMC1 reference) — <https://github.com/jixunmoe/qmc-decode>
- `ownlight6/qmc-decoder` (`src/qmc1.rs`, QMC1 key-table description) —
  <https://github.com/ownlight6/qmc-decoder>
- `Fervent-Tempo/AF-Media-Bar` issue #263 (local QRC uses QMC1; LDDC `QrcType.LOCAL`) —
  <https://github.com/af-desktop/AF-Media-Bar/issues/263>
