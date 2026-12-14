# Лицензии и источники ассетов VR-планетария

## Модель и текстуры

| Ассет | Источник | Лицензия |
|---|---|---|
| `Assets/Assets Solar System/солнечная система.glb` (меши планет, текстуры Солнца, Меркурия, Земли, Луны, Марса, Юпитера, Сатурна, колец Сатурна, Урана, Нептуна) | Модель заказчика | Предоставлена заказчиком |
| `Textures/Planets/venus.jpg` (в модели у Венеры нет текстуры) | Solar System Scope, «2k_venus_atmosphere.jpg», https://www.solarsystemscope.com/textures/ (на основе данных NASA) | CC BY 4.0, https://creativecommons.org/licenses/by/4.0/ — указание автора: «Solar System Scope» |
| `Textures/Planets/moon.png`, `uranus.png`, `neptune.png`, `saturn_rings.png` | Те же изображения из GLB, конвертированы из WebP в PNG (Blender 4.2) | Как у модели |

## Небо

| Ассет | Источник | Лицензия |
|---|---|---|
| `Textures/Sky/procedural_starfield.png` | Процедурная генерация (`Editor/SkyboxBuilder.cs`) | Собственная разработка проекта |

## Шрифт

| Ассет | Источник | Лицензия |
|---|---|---|
| `Fonts/Inter-Regular.ttf` и `Fonts/Inter-Regular Cyrillic SDF.asset` | Inter, Rasmus Andersson, https://rsms.me/inter/ (копия из Unity VR Template) | SIL Open Font License 1.1, https://openfontlicense.org |

## Звук

| Ассет | Источник | Лицензия |
|---|---|---|
| `Audio/sfx_hover.wav`, `sfx_select.wav`, `sfx_return.wav`, `sfx_panel.wav` | Процедурный синтез (`Editor/ProceduralAudio.cs`) | Собственная разработка проекта |
| `Audio/music_ambient_procedural.wav` | Процедурный синтез (`Editor/ProceduralAudio.cs`) | Собственная разработка проекта |

## Данные

| Данные | Источник |
|---|---|
| Орбитальные элементы планет | E. M. Standish, JPL/Caltech, «Keplerian Elements for Approximate Positions of the Major Planets», Table 1, https://ssd.jpl.nasa.gov/planets/approx_pos.html (общественное достояние, NASA) |
| Элементы орбиты Луны | J. Meeus, «Astronomical Algorithms», 2-е изд., гл. 47 (средние элементы) |
| Радиусы, периоды, наклоны осей | NASA GSFC Planetary Fact Sheet, https://nssdc.gsfc.nasa.gov/planetary/factsheet/ |
| Полюса вращения | IAU WGCCRE 2015 (Archinal et al., 2018) |
| Тексты описаний | «Информация о солнечной системе.docx» (заказчик) |
