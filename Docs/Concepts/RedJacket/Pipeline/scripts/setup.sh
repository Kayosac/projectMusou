#!/bin/bash
# bash setup.sh <empty work folder> <folder with model.fbx, sheet.png, tex/base.jpg, tex/normal.jpg>
set -e
here="$(cd "$(dirname "$0")" && pwd)"; mkdir -p "$1"; W="$(cd "$1" && pwd)"; R="$(cd "$2" && pwd)"
cp "$here"/*.py "$here"/*.sh "$here"/*.c "$here"/*.json "$here"/*.npy "$W"/
cp -r "$here/../templates" "$W/templates"
mkdir -p "$W/raw" "$W/out" "$W/dl" "$W/deliver/Textures"; cp -r "$R/tex" "$W/raw/"; cp "$R/model.fbx" "$W/raw/"; cp "$R/sheet.png" "$W/ref.png"
sed -i "s#__WORK__#$W#g" "$W"/*.py
python3 -c "import bpy,cv2,scipy,torch,matplotlib,PIL,yaml" 2>/dev/null || { pip install --break-system-packages bpy==5.1.2 numpy scipy opencv-python-headless pillow matplotlib pyyaml; pip install --break-system-packages torch --index-url https://download.pytorch.org/whl/cpu || pip install --break-system-packages torch; }
gcc -O3 -march=native -ffast-math -shared -fPIC "$W/ras.c" -o "$W/libras.so" -lm
[ -f "$W/dl/anime6b.pth" ] || curl -sSL -o "$W/dl/anime6b.pth" https://github.com/xinntao/Real-ESRGAN/releases/download/v0.2.2.4/RealESRGAN_x4plus_anime_6B.pth
echo "ready: $W"
