# Test fonts

- `Fredoka-SemiBold.ttf`: Fredoka by The Fredoka Project Authors, SIL Open Font License 1.1 (`Fredoka-OFL.txt`; the
  licence names no Reserved Font Name). Made from Google Fonts' variable `Fredoka[wdth,wght].ttf` as a static
  instance at weight 600 and width 100, with overlapping outlines merged:
  `python -m fontTools.varLib.instancer "Fredoka[wdth,wght].ttf" wght=600 wdth=100 --static --update-name-table --remove-overlaps`.
