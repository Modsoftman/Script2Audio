# Third-party licenses

script2audio has [its own license](https://github.com/Modsoftman/Script2Audio/blob/main/LICENSE). It is built with the work of others, listed here, which keeps its own licenses. The affiliate link condition in script2audio's license doesn't apply to any of it.

The setup installs the full text of each license that isn't below in the `licenses` folder, inside the folder of the app.

## Components

| Component | What it does | Copyright | License |
|---|---|---|---|
| [LAME](https://lame.sourceforge.io/) 3.100 | Encodes MP3s | © 1999-2011 The L.A.M.E. Team | LGPL 2 or later: see [LAME](#lame) |
| [NAudio.Lame](https://github.com/Corey-M/NAudio.Lame) | Connects the app to LAME | © 2013-2022 Corey Murtagh | [MIT](#mit-license) |
| [OggVorbisEncoder](https://github.com/SteveLillis/.NET-Ogg-Vorbis-Encoder) | Encodes Ogg Vorbis files | © 2016 Steve Lillis | [MIT](#mit-license) |
| [NAudio](https://github.com/naudio/NAudio) | Reads and resamples audio | © Mark Heath | [MIT](#mit-license) |
| [NLayer](https://github.com/naudio/NLayer) | Decodes MP3s | © Mark Heath, Andrew Ward | [MIT](#mit-license) |
| [NVorbis](https://github.com/NVorbis/NVorbis) | Decodes Ogg Vorbis files | © 2021 Andrew Ward | [MIT](#mit-license) |
| [SDL](https://www.libsdl.org/) 3 | Plays audio | © 1997-2026 Sam Lantinga | [zlib](#zlib-license) |
| [SDL3-CS](https://github.com/ppy/SDL3-CS) | Connects the app to SDL | © 2024 ppy Pty Ltd | [MIT](#mit-license) |
| [Markdig](https://github.com/xoofx/markdig) | Makes the help pages | © Alexandre Mutel | [BSD 2-Clause](#bsd-2-clause-license) |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) | The windows | © 2013-2026 The AvaloniaUI Project | [MIT](#mit-license) |
| [Bravura](https://github.com/steinbergmedia/bravura) | Music font for the score | © 2026 Steinberg Media Technologies GmbH | SIL Open Font License 1.1, in `licenses/Bravura.txt` |
| [MicroCom](https://github.com/kekekeks/MicroCom) | Used by Avalonia | © 2021 Nikita Tsukanov | [MIT](#mit-license) |
| [Tmds.DBus](https://github.com/tmds/Tmds.DBus) | Used by Avalonia | © Tom Deseyn | [MIT](#mit-license) |
| [ANGLE](https://chromium.googlesource.com/angle/angle) | Draws the windows | © 2018 The ANGLE Project Authors | BSD 3-Clause, in `licenses` |
| [SkiaSharp and HarfBuzzSharp](https://github.com/mono/SkiaSharp), with Skia and HarfBuzz | Draw the windows and their text | © 2015-2016 Xamarin, Inc., © 2017-2018 Microsoft Corporation, and others | MIT and others, in `licenses` |
| [.NET](https://github.com/dotnet/runtime) | Runs the app | © .NET Foundation and Contributors | MIT and others, in `licenses` |
| [Footsteps - Wood](https://freesound.org/people/Fewes/sounds/234263/) on Freesound | The `woodstep` of foley | © 2014 Fewes, © 2012 DWOBoyle | [CC BY 3.0 and 4.0](#recordings) |
| [Footsteps - Stone, Rock, Concrete, Cement](https://freesound.org/people/SecureSubset/sounds/813622/) on Freesound | The `stonestep` of foley | SecureSubset | [CC0](#recordings) |
| [Three recordings of doors](#recordings) on Freesound | The `dooropen` and `doorshut` of foley | Pfannkuchn, reconsider59, altfuture | [CC0](#recordings) |
| [Two recordings of knocks](#recordings) on Freesound | The `knock` of foley | khenshom, yitibit | [CC0](#recordings) |
| [Seven recordings of thunder](https://bigsoundbank.com/) on BigSoundBank | The `thunder` of weather | Joseph Sardin, and Axeline T. | [CC0](#recordings) |
| [Eight recordings of thunder](#recordings) on Freesound | The `thunder` of weather | Fission9, cognito perceptu, Infinita08, fattirewhitey, foad | [CC0](#recordings) |
| [Salamander Grand Piano](#recordings) 3 | The `piano` | Alexander Holm | [Public domain](#recordings) |
| [University of Iowa Musical Instrument Samples](#recordings) | The `violin`, the `viola`, the `cello` and the `double bass` | Lawrence Fritts, University of Iowa Electronic Music Studios | [Free for any use](#recordings) |
| [VSCO 2: Community Edition](#recordings) | The `trumpet` | Versilian Studios, Sam Gossner | [CC0](#recordings) |
| [Versilian Community Sample Library](#recordings) | The `timpani` | Versilian Studios | [CC0](#recordings) |

## LAME

script2audio uses LAME, unchanged, to encode MP3s. LAME is free software under the GNU Library General Public License, version 2 or, if you prefer, any later version. The text is in `licenses/LAME.txt`, and [in the repository](https://github.com/Modsoftman/Script2Audio/blob/main/licenses/LAME.txt).

LAME is in files of its own, `libmp3lame.64.dll` and `libmp3lame.32.dll`, so you can replace it with another version of it. Nothing in script2audio's license stops you from changing LAME, or from reverse engineering script2audio to find out why a changed LAME doesn't work with it.

Its source code is [lame-3.100.tar.gz](https://sourceforge.net/projects/lame/files/lame/3.100/), from the LAME project.

## Recordings

The `woodstep` of foley is made from [Footsteps - Wood](https://freesound.org/people/Fewes/sounds/234263/) by Fewes on Freesound, under the [Creative Commons Attribution 3.0 license](https://creativecommons.org/licenses/by/3.0/). Fewes mixed that from [Footsteps-Stairs-Wooden-Hollow-05.wav](https://freesound.org/people/DWOBoyle/sounds/152788/) by DWOBoyle, under the [Creative Commons Attribution 4.0 International license](https://creativecommons.org/licenses/by/4.0/), and [Footsteps](https://freesound.org/people/jmdh/sounds/178990/) by jmdh, which is in the public domain ([CC0](https://creativecommons.org/publicdomain/zero/1.0/)). It was changed: cut into steps, which were brought to the same level.

Its `stonestep` is made from [Footsteps - Stone, Rock, Concrete, Cement](https://freesound.org/people/SecureSubset/sounds/813622/) by SecureSubset on Freesound, which is in the public domain (CC0), in the same way.

Its `dooropen` and `doorshut` are made from these, which are all in the public domain (CC0). They were changed: cut into single sounds, faded out, made mono, and brought to the same level, with the highest peaks pushed down.

- [Wooden door 1, opening and closing with different speeds and articulations](https://freesound.org/people/Pfannkuchn/sounds/342873/) by Pfannkuchn on Freesound, which `dooropen` is made from alone
- [wooden door opening and closing](https://freesound.org/people/reconsider59/sounds/397992/) by reconsider59 on Freesound
- [Door Slammed](https://freesound.org/people/altfuture/sounds/174643/) by altfuture on Freesound

Its `knock` is made from these, which are both in the public domain (CC0), and were changed in the same way.

- [Angry door knocks - Wooden door.wav](https://freesound.org/people/khenshom/sounds/479333/) by khenshom on Freesound, for all but the hardest
- [Loud Knocking-Banging Interior Room Door.wav](https://freesound.org/people/yitibit/sounds/402441/) by yitibit on Freesound, for the hardest, and mixed with the other for the firm ones

The `thunder` of weather is made from these, which are all in the public domain (CC0). They were changed: trimmed, faded out, two of them filtered, made mono, and brought to the same level.

- Thunder 1, 2, 4, 6, 7, 9 and 11 (IDs 2718, 3113, 3115, 3179, 3180, 3182 and 3184) from [BigSoundBank](https://bigsoundbank.com/), by Joseph Sardin, and all but the first also by Axeline T.
- [Thunderclap](https://freesound.org/people/Fission9/sounds/534023/) and [Thunder, Close](https://freesound.org/people/Fission9/sounds/505113/) by Fission9 on Freesound
- [thunder crack.wav](https://freesound.org/people/cognito%20perceptu/sounds/347853/), [thunder sharp dry crack.wav](https://freesound.org/people/cognito%20perceptu/sounds/536900/) and [thunder dry crack rumble.wav](https://freesound.org/people/cognito%20perceptu/sounds/536903/) by cognito perceptu on Freesound
- [Lightning Thunder Crack](https://freesound.org/people/Infinita08/sounds/729539/) by Infinita08 on Freesound
- [Lightning Strike.mp3](https://freesound.org/people/fattirewhitey/sounds/523905/) by fattirewhitey on Freesound
- [Thunderstorm lightning strike](https://freesound.org/people/foad/sounds/243614/) by foad on Freesound

The app also varies the pitch, the brightness and the loudness of each of these as it plays.

The `piano` is made from the [Salamander Grand Piano](https://archive.org/details/SalamanderGrandPianoV3), version 3, by Alexander Holm, a Yamaha C5. It was published under the [Creative Commons Attribution 3.0 license](https://creativecommons.org/licenses/by/3.0/), and [its author put it in the public domain](https://rytmenpinne.wordpress.com/sounds-and-such/salamander-grandpiano/) on 4 March 2022. The recordings were changed: some were picked, tuned, trimmed, faded out and brought to the same level, and the two sides of each were lined up.

The `violin`, the `viola`, the `cello` and the `double bass` are made from the [Musical Instrument Samples](https://theremin.music.uiowa.edu/MIS.html) of the University of Iowa Electronic Music Studios, by Lawrence Fritts, which "may be downloaded and used for any projects, without restrictions". The recordings were changed: some were picked, cut into single notes, cleaned of noise, tuned, trimmed, made steady, and brought to the same level and a similar brightness, and the overtones of the high notes were evened out.

The `trumpet` is made from [VSCO 2: Community Edition](https://github.com/sgossner/VSCO-2-CE) by Versilian Studios and Sam Gossner, which is in the public domain ([CC0](https://creativecommons.org/publicdomain/zero/1.0/)). The recordings were changed: some were picked, made mono, tuned, moved to the notes between them, trimmed, made steady, and brought to the same level.

The `timpani` are made from "Timpani 1" of the [Versilian Community Sample Library](https://github.com/sgossner/VCSL) by Versilian Studios, which is in the public domain ([CC0](https://creativecommons.org/publicdomain/zero/1.0/)). The recordings were changed: some were picked, tuned, trimmed, faded out, made narrower in stereo, and brought to the same level.

## MIT License

This applies to each component that the table links here, with its copyright.

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## BSD 2-Clause License

This applies to Markdig, with its copyright. All rights reserved.

Redistribution and use in source and binary forms, with or without modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer.
2. Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

## zlib License

This applies to SDL, with its copyright.

This software is provided 'as-is', without any express or implied warranty. In no event will the authors be held liable for any damages arising from the use of this software.

Permission is granted to anyone to use this software for any purpose, including commercial applications, and to alter it and redistribute it freely, subject to the following restrictions:

1. The origin of this software must not be misrepresented; you must not claim that you wrote the original software. If you use this software in a product, an acknowledgment in the product documentation would be appreciated but is not required.
2. Altered source versions must be plainly marked as such, and must not be misrepresented as being the original software.
3. This notice may not be removed or altered from any source distribution.
