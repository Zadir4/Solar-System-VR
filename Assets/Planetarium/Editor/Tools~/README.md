# Конвертация WebP-текстур модели

В `солнечная система.glb` четыре текстуры хранятся в WebP (кольца Сатурна, Луна, Уран, Нептун).
Unity не декодирует WebP, поэтому они один раз сконвертированы в PNG установленным Blender 4.2:

1. Извлечь изображение из GLB (байты bufferView изображения).
2. `blender -b --factory-startup -P webp_to_png_blender.py -- <in.webp> <out.png>`

Результат лежит в `Assets/Planetarium/Textures/Planets/` под именами `saturn_rings.png`, `moon.png`,
`uranus.png`, `neptune.png`. Импортёр `Planetarium → Import Data` использует эти PNG.
