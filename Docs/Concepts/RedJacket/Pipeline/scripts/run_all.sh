#!/bin/bash
# the whole build of the sample character, in the real order. For a new model the scripts are edited first, step by step.
set -e; cd "$(dirname "$0")"; q(){ echo "== $*"; "$@" 2>&1 | { grep -vE "FBX version|Warning|WARNING|^\s*$|Remesh|Saved|Time:" || true; } | tail -${T:-6}; }
q python3 up.py                          # texture x4
q python3 insp.py; q python3 look1.py    # components -> cid.npy
q python3 seg1.py                        # uv islands -> isl.npy
q python3 bright.py                      # texel -> 3D map of the raw mesh -> ras4k.npz
q python3 head1.py; q python3 head2.py; q python3 head4.py; q python3 uvface.py; q python3 chkmouth.py
q python3 body1.py; q python3 extras.py; q python3 assemble.py
q python3 paint_face.py 4096; q python3 paint_body.py
rm -f ao_*.png; q python3 bake.py
q python3 hfield.py; q python3 paint_hair.py; q python3 ao_mul.py; q python3 -c "import build;build.maps()"
q python3 rig.py; q python3 hips.py; q python3 export_fbx.py; T=30 q python3 val.py; q python3 unity.py
echo "ALL DONE"
