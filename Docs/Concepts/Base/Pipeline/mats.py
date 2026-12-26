"""Материалы: одни числа для примерки здесь и для Unity. цвет sRGB, металл, гладкость, лист, свечение (доля от полного)."""
import json
M = {}
def m(n, c, metal=0, smooth=.4, base=None, mask=None, normal=None, glow=None, tile=1): M[n] = dict(name=n, color=c, metal=metal, smooth=smooth, base=base or "", mask=mask or "", normal=normal or "", glow=glow or [0, 0, 0], tile=tile)
for n in ("Board_work1", "Board_work2", "Board_sealed", "Card_drum", "Card_mechanic", "Card_mapper", "Card_chance", "Card_swap", "Card_rush", "Card_cure", "Card_partner"): m("PCB_" + n, [1, 1, 1], 1, 1, n + "_Base", n + "_Mask", n + "_Normal")
m("Parts", [1, 1, 1], 1, 1, "Parts_Base", "Parts_Mask")
W = dict(base="Wear_Base", mask="Wear_Mask")
m("Black", [.05, .05, .055], 0, .62, **W); m("Rubber", [.035, .035, .038], 0, .3, **W); m("Char", [.03, .027, .025], 0, .2, **W)
m("Tin", [.78, .78, .79], 1, 1.05, **W); m("Gold", [.95, .74, .38], 1, 1.1, **W); m("Steel", [.62, .63, .65], 1, 1.0, **W); m("Alu", [.6, .62, .65], 1, .85, **W); m("Copper", [.85, .47, .3], 1, 1.0, **W); m("Brass", [.76, .6, .32], 1, .95, **W)
m("Rail", [.16, .17, .19], .85, .75, **W); m("Ceramic", [.6, .5, .38], 0, .6, **W); m("Beige", [.8, .77, .68], 0, .6, **W); m("FR4", [.36, .42, .2], 0, .5, **W); m("CardEdge", [.12, .12, .1], 0, .5, **W)
m("CableBlack", [.045, .045, .05], 0, .75, **W); m("CableRed", [.42, .04, .035], 0, .75, **W); m("CableYellow", [.62, .42, .05], 0, .75, **W); m("CableBlue", [.06, .12, .3], 0, .75, **W)
m("Floor", [1, 1, 1], 1, 1, "Floor_Base", "Floor_Mask", "Floor_Normal")
m("Guide", [.5, .55, .55], 0, .8, glow=[.25, .95, .8]); m("Track", [.95, .74, .38], 1, .7); m("Heart", [.9, .92, .95], 0, .9, glow=[1, .93, .86]); m("DeadGlass", [.03, .035, .04], 0, .75); m("Ember", [.12, .05, .03], 0, .4, glow=[1, .22, .05])
m("Fluid", [.5, .02, .03], 0, .97); m("Glass", [.05, .06, .08], .3, 1.0)
m("Strip", [.6, .7, .8], 0, .5, glow=[.2, .5, .9]); m("LedBlue", [.3, .4, .6], 0, .5, glow=[.2, .55, 1]); m("LedAmber", [.6, .4, .1], 0, .5, glow=[1, .5, .1])
if __name__ == "__main__": json.dump(dict(items=list(M.values())), open("out/materials.json", "w"), ensure_ascii=False, indent=0)
