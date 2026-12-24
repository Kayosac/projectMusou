# Лабораторная смена

Шесть сотрудников после пандемии. На каждом остались пропуск с бирюзовой полосой и белый браслет на левом запястье. Внешность и рабочая одежда различаются, поражения кожи следуют одному рисунку. Указаны стороны самого персонажа.

| [01 · Старший научный сотрудник](01-Senior-Scientist-T-Front.png) | [02 · Исследовательница](02-Researcher-T-Front.png) | [03 · Младший научный сотрудник](03-Junior-Scientist-T-Front.png) |
| --- | --- | --- |
| ![Старший научный сотрудник](01-Senior-Scientist-T-Front.png) | ![Исследовательница](02-Researcher-T-Front.png) | ![Младший научный сотрудник](03-Junior-Scientist-T-Front.png) |
| Длинный халат, жилет и две ручки. Корка захватывает правый висок и щёку. | Халат с косой застёжкой и поясом. Пластины над переносицей стягивают левое веко. | Укороченный халат поверх худи, защитные очки и блокнот. Корка спускается от подбородка к горлу. |

| [04 · Охранник](04-Security-T-Front.png) | [05 · Лаборантка](05-Lab-Assistant-T-Front.png) | [06 · Техник по оборудованию](06-Maintenance-T-Front.png) |
| --- | --- | --- |
| ![Охранник](04-Security-T-Front.png) | ![Лаборантка](05-Lab-Assistant-T-Front.png) | ![Техник по оборудованию](06-Maintenance-T-Front.png) |
| Фуражка, рация и ключи от проходной. Кожу у левого угла рта тянет вверх. | Полупрозрачный фартук и одна синяя перчатка. Поражены обе скулы и правая сторона переносицы. | Комбинезон, противошумные наушники и заплата на колене. Корка покрывает правую щёку и почти всё правое предплечье. |

Каждый файл — отдельный PNG 1254 × 1254. Вид спереди в Т-позе. Для модели сохраняем обычное положение костей и суставов. Рост персонажей в игре можно выбрать независимо от масштаба рисунка.

## Промпты встроенного генератора image_gen

[Образец для позы, стиля и фактуры кожи](../Passerby-T-Front.png). Каждый запрос состоит из общего начала, одного описания персонажа и общего заключительного блока.

<details>
<summary>Начало каждого запроса</summary>

```text
Use case: stylized-concept
One individual full body FRONT T-POSE character reference for 3D modeling, original Japanese science fiction action game. One square 1:1 image, as high resolution as possible. The picture provided is the style, disease, scale and pose guide ONLY. Replace that commuter with a new, completely different civilian employed at a research laboratory. Match the guide's finely inked mature Japanese animation design, textured painterly cel shading, neutral clarity, and the exact pose. No raincoat. One carefully resolved character alone.
Mandatory orthographic T pose seen exactly from the front, at rest. Perfectly intact standard adult Unity Humanoid skeleton with normal joint placement. No action. Level head facing straight forward, no tilt, vertical spine, symmetrical weight, shoulders and both arms FULLY STRAIGHT HORIZONTAL from shoulder through elbow and wrist to extended fingertips at the same height across the canvas, a capital T like the pose guide. Palms facing down to floor, thumbs forward, five normal fingers per hand. Legs straight, small space between feet, both feet flat and pointing directly at camera. Frame the whole person as large as possible with a clear thin margin around head, soles and outstretched fingers at both sides. No cropping. No perspective or foreshortening. Solid very light cool grey background. Diffuse neutral studio light, legible folds, subtle wear and dirt, no cast shadow.
Illness shared with the guide: grotesque unmistakable disfigurement in the skin and soft tissue ONLY. Clusters of low, dark matte angular scabs, like cross sections of short black basalt columns embedded in puckered grey-violet flesh, deep radial wrinkles contracting around them, tiny pitted holes where crusts dropped away. Ink-black eye sockets with tiny ember-red pupil points, a dead vacant expression. Face visibly disfigured even at thumbnail size. Repeat the irregular crusts on the bare forearms and backs of the hands. All bones and joints remain normal, no extra growths changing the skeleton. Preserve the individual's age, ethnicity and human identity. No blood or gore. Fabric and equipment remain ordinary.
Staff design shared across the set: a small vertical rectangular off-white plastic staff pass with a TEAL header, tiny grey portrait square and no readable writing clipped to the chest. One plain narrow matte white identification bracelet around the bare anatomical LEFT wrist (screen RIGHT). The badge and band do not glow. Keep both wrists visible.
```
</details>

<details>
<summary>Старший научный сотрудник</summary>

```text
New character: a very lean male research professor aged 64, long angular lined face, receding silver hair swept back to either side, thin grey moustache, slightly crooked round wire-rimmed reading glasses with one hairline crack, tired and recognisable. Plain LONG white laboratory coat, worn open to just below the knees, long notched lapels, two large hip pockets, rolled-up white sleeves just below the elbows, two dark fountain pens in breast pocket. Clearly separate white lab coat silhouette from grey backdrop with fine cool shadows at the hem. Under it a muted moss-green V-neck knitted sweater vest over a light blue collared shirt and faded wine-coloured necktie. High-waisted dark charcoal pleated suit trousers and worn brown oxford shoes. His signature is an ugly fan of dense black angular scabs spreading from his anatomical RIGHT ear (screen LEFT) over the cheek towards one corner of his mouth. The skin has pulled the lip back and reveals a few irregular normal teeth stuck in a permanent asymmetrical grimace, while his other cheek and hairline remain ordinary. One lower eyelid puckers down behind the transparent glasses. Irregular black patches along thin forearms down to the hands.
```
</details>

<details>
<summary>Исследовательница</summary>

```text
New character: elegant strong-built mature Black woman scientist, 43, deep brown skin, high cheekbones, thin silver stud earrings, tightly braided hair gathered into one high round bun highlighted with two fine silver-grey braids, forehead uncovered. Her warm off-white scientist's lab coat is fully fastened, distinctive high stand collar, a diagonal wrap front with side row of dark pressure snaps and matching cloth belt with a flat buckle. Knee-length scientific coat has a fitted waist, boxy patch pockets and sleeves ending just below elbows, over straight dark plum trousers and practical white leather lace-up shoes. Two blue and red pen clips at a small breast pocket. No glasses. Keep the coat neat with a slight grey stain on its lower hem. Her illness has formed a powerful asymmetrical crown of LOW black basalt scabs embedded in the skin across the middle of her forehead, sweeping down to her LEFT eyebrow (viewer RIGHT) and down the bridge of her nose. Wrinkles draw her left eyelid almost shut; the other is open and dead with a red point. The central upper lip puckers upward under the contracted nose, but the jaw remains square and centered. Face severely marred yet recognisable. Preserve rich brown skin outside the pale ashy ridges, including on the neck and arms. One dense patch around the right elbow, clustered black facets on both hands.
```
</details>

<details>
<summary>Младший научный сотрудник</summary>

```text
New character: a lean lanky young ADULT male scientist aged 26, freckled pale skin, prominent narrow nose, unruly and tightly curly copper-red hair, subtle ginger stubble. A pair of chunky clear protective laboratory goggles with a faded deep blue elastic band pushed up on top of his hair, fully revealing his eyes and forehead. His short, slightly rumpled white laboratory coat ends mid-thigh, notched lapels and patch pockets, only ONE middle button fastened. Rolled sleeves on coat up to the elbows. Navy hood of a dark blue casual sweatshirt folded over the outside of the lapels, no writing or symbols. Faded light khaki chinos with cuffs turned up and mismatched off-white laces in dark high top canvas sneakers. A small dark teal notebook with paper tabs is sticking out of one hip pocket; ink spots on the opposite pocket. 
His signature is severe and ugly black basalt crust pulling the centre of the LOWER lip down and draping across a bumpy chin to the throat. A small row of ordinary human lower teeth is exposed over the contracted skin. Dense charcoal pitting and deep radiating wrinkles on the LOWER face, grey ash tissue. Both eyes are too wide, deep black with pinprick red pupils. Forehead and cheekbones above the lesions remain freckled. Heavy clusters on the wrist tendons and on one forearm. A normal human face and jaw structure without skeletal changes.
```
</details>

<details>
<summary>Охранник</summary>

```text
New character: a stocky, broad and heavyset middle-aged male Japanese private security guard of a laboratory, about 48, a thick neck, square face, a bit of soft belly above his duty belt, buzz cut dark hair and a five o'clock shadow. Classic navy peaked uniform cap with a small silver geometric shield pin above a black visor, pushed back enough to clearly see his whole face. A slightly faded slate-blue SHORT-SLEEVED security uniform shirt, dark navy shoulder epaulettes, two buttoned chest pockets, navy tie and plain shield-shaped fabric patch on one sleeve. A small black radio mic clipped high on chest with visible coiled cable running to a black radio on the belt. One metal ring of three ordinary keys hangs from belt opposite radio. Wide black belt, navy straight uniform trousers with sewn creases, lace-up black leather service shoes. Unarmed building security employee, no weapon holster or body armor. White wristband, and same staff pass. Broad silhouette easy to read at a distance.
His horrible, visually dominant disease is a diagonal chain of deeply embedded chunky BLACK graphite scabs across the bridge of the nose and the cheekbone into his LEFT temple (screen RIGHT). One side of his nose is drawn up by the contracted skin and one swollen eyelid sealed shut by a mass of deeply wrinkled grey flesh. Mouth pulled upwards on that side exposing a small strip of normal human teeth. One tiny ember-red point in an otherwise black visible eye. The skin on the underside of his chin and the intact side is still that of a recognisable local guard. Extensive charcoal lesions with violet wrinkled edges across both large bare forearms and knuckles, one arm noticeably blacker.
```
</details>

<details>
<summary>Лаборантка</summary>

```text
New character: a petite 31-year-old East Asian female laboratory assistant, soft round cheeks, dark short straight hair, a few uneven black locks escaping a pale blue-green disposable bouffant hair cap. Plain muted lagoon TEAL short-sleeved V-neck scrubs shirt with the matching loose scrub trousers, a very thin translucent milky disposable protective apron over it, almost transparent, with a pale bib ending just above knees, delicate diagonal crinkles and two small strap edges. White fabric badge with teal header clipped high up. In a small thigh pocket a slim yellow marker. Off-white closed rubber clinical clogs with ventilation dots over white ankle socks. Her anatomical RIGHT hand (screen LEFT) still wears a single dark blue nitrile glove with a rolled edge at the wrist. Her anatomical LEFT hand on the other side is bare, with black basalt patches and a white wristband. Both forearms uncovered. Face and throat unobstructed, no mask or eyewear. The medical work clothes are practical and modest.
Highly grotesque distinctive deformation: a wide band of charcoal-black low faceted skin crusts over BOTH cheekbones under the eyes arches over the top of the nose, becoming denser under her right eye and reaching toward one ear. Both eye sockets sunken black, two red pinpricks, lower eyelid pulled very deeply down on one side, the skin around the nose pulled up on the other side. Lips slack slightly parted, with a half row of small ordinary teeth showing in the corner, a dark run of crust following the side of her throat. A pale unblemished chin, recognizable rounded face. Open vacant gaze. Both exposed forearms have strong black crusts above the wrists, the bare hand too.
```
</details>

<details>
<summary>Техник по оборудованию</summary>

```text
New character: a stocky, broad-shouldered practical female facilities technician aged 49 working in the laboratory's machine room. Full figure with powerful arms, tan weathered face, thick arched brows, short dark brown choppy pixie cut hair with prominent silver streaks at the temples. Small plain silver ear studs. Worn amber yellow chunky hearing protectors resting down around the base of the neck only, NOT covering head, face or ears. A faded deep olive painter's work coverall with a center zipper, top collar unzipped to the sternum revealing an oatmeal crew-neck cotton undershirt, orange narrow industrial safety piping across the front shoulder yoke, sleeves rolled to just above elbows. Matte reinforced darker olive knees, a worn seam repaired with a square patch. Same teal stripe laboratory ID pass at chest. A wide dark brown leather belt, a practical little leather tool pouch to one side of waist with the top of a small insulated red screwdriver peeking out, a small yellow tape measure on the opposite hip. Sturdy brown work boots, empty bare hands. No cap or helmet, no combat gear, no visible brand or lettering. A believable woman everybody at the lab would know.
Her grotesque illness makes a continuous irregular BLACK swathe of shallow chipped basalt crusts on one side from her anatomical RIGHT temple (screen LEFT) down by the ear to the entire right corner of her mouth, sinking into a broad fan of deeply folded grey-purple skin on one side of the jaw and neck. Right lip pulled outwards far enough to uncover a patch of irregular ordinary teeth. Right eyelid twisted upward, other eye very dark with red pinprick; much of her forehead and nose are intact. Asymmetrically extreme on one thick bare forearm, a dark angular river of embedded lesions almost from elbow to fingertips on screen LEFT, with only a few small charcoal scabs up the underside of the other wrist. Standard human skull and intact human hands, no skeletal deformation.
```
</details>

<details>
<summary>Заключительный блок</summary>

```text
Only one figure, no duplicate, extra view, border, text, legend, graphics, lettering, typography, numbers, brand logos, environment or floor. Hands empty. No hunched or dramatic pose, bent elbows, sloping arms, cropped fingers or hidden feet. No face mask, fangs, horns, bone deformity, spikes, floating debris, splashes, neon effects, weapons, or fantasy armor.
```
</details>
