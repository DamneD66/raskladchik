#!/bin/sh
# Сборка на Linux: apt install mono-devel; python3 prep.py (нужны ru_full.txt/en_full.txt из hermitdave/FrequencyWords)
mcs -nologo -codepage:utf8 -optimize+ -target:winexe -sdk:4.5 -win32icon:app.ico \
  -r:System.Windows.Forms.dll -r:System.Drawing.dll \
  -resource:en.dic.gz,en.dic.gz -resource:ru.dic.gz,ru.dic.gz \
  -out:Raskladchik.exe Detector.cs Program.cs AssemblyInfo.cs
