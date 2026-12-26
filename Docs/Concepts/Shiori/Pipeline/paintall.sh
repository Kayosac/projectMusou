set -e
python3 paint_body.py; python3 paint_face.py
[ "$1" = nobake ] || python3 bake.py 2>&1 | grep -E "Error|^[a-zA-Z]+ [0-9.]+$" || true
cp tx_body_base.png tx_body_base0.png; cp tx_face_base.png tx_face_base0.png
python3 hfield.py >/dev/null; python3 paint_hair.py; python3 ao_mul.py
