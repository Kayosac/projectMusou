# Прохожий

Рядовой противник из резерва. Рабочий вариант для Musou.

[Основной референс для моделирования, вид спереди в Т-позе](Passerby-T-Front.png) · [Эскиз с крупным планом лица](Passerby-Study.png)

[Ещё четыре горожанина в Т-позе](Variants/README.md)

[Лабораторная смена · шесть сотрудников в Т-позе](Laboratory/README.md)

## Что взято из лора

В [«musou: мир и лор»](https://claude.ai/artifact/6h3jnAnauMHi2iztCzs6Ns#6e0a4c4a-827d) пандемия застала в резерве уже опустошённые тела. Причина болезни неизвестна. В раскадровке парень в жёлтом дождевике узнаётся и [на переходе](kayospace://board/musou-lore-video?element=01MAGEVAV0S6W7J0VJ2NEEDD8N), и [у ворот резерва](kayospace://board/musou-lore-video?element=01MAGF6Z9KZS7MDCCG2SG9R6HY). Дождевик и белый браслет связывают эти два кадра.

## Как показать болезнь

Предлагаю взять форму базальтовых столбов на побережье и повторить её в чёрной корке на коже. Это зрительная рифма с пейзажем. Происхождение болезни остаётся открытым.

1. На виске и тыльной стороне кисти появляются тёмные углубления с лиловым ободком. Даже на ранней стадии ткань вокруг них собирается мелкими складками.
2. Отдельные пятна срастаются в низкие угловатые пластины. Кожа стягивается к ним. На лице складки сходятся у наружного края глаза и угла рта.
3. У рядового врага левое веко почти сомкнулось, верхняя губа с этой стороны поднята и обнажает несколько зубов. Даже когда рот расслаблен, оскал остаётся. В открытом правом глазу заметна маленькая красная точка. На предплечьях корка прерывается у запястья, под белым браслетом.

Для других жителей можно менять место стяжения. Корка под подбородком оттянет вниз середину нижней губы. Очаг на переносице соберёт кожу к центру и оставит глаза узкими щелями. В каждом варианте сохраняются узнаваемая одежда, спокойная мимика на здоровой стороне и одна бытовая деталь вроде трёх белых стежков на кармане.

## Для модели

- Основной ракурс задаёт пропорции и положение деталей. Поражение лица, браслет, разрыв рукава и зашитый карман находятся слева у персонажа, справа для зрителя. На поисковом эскизе со спины разрыв рукава отражён ошибочно.
- Сохраняем стандартный скелет Unity Humanoid, положение глазниц, прикус, оси суставов и длину пальцев. Стяжение века и губы задаём формой поверхности лица. На руках достаточно цвета и рельефа кожи.
- В толпе важнее всего тёмное пятно от виска к шее и чёрные участки на руках. Красный зрачок не даёт ореола, чтобы [вспышка перед ударом](../../../musou/Assets/Characters/Enemy/Scripts/EnemyBody.cs#L55) оставалась заметной. В ближнем плане видны поры, края пластин и швы на одежде.

<details>
<summary>Промпты встроенного генератора image_gen</summary>

### Основной вид спереди

Референс — `Passerby-Study.png`.

```text
Use case: precise-object-edit
Using the provided character model sheet as the ONLY reference, redraw the exact same disfigured adult man in ONE strict full body FRONT VIEW ORTHOGRAPHIC T-POSE for a 3D character artist and Unity Humanoid rigging. Square canvas, 1:1, high resolution 2048 x 2048. This is a single front modeling reference drawing without any other views. No portrait inset. No text. No diagrams. 
Absolute priority is the perfect T-pose and front view. Face, skull, torso, belt, both knees and both shoes point straight toward the camera. Level chin, vertical spine, no head tilt, no slouch. Perfect bilateral symmetry of the neutral skeleton from the front. Shoulders relaxed and level. Both arms abducted exactly 90 degrees, straight out horizontally to the left and right edges of the picture. Both elbows straight. Shoulders, elbows, wrists, hands and fingertips on one continuous horizontal line parallel to top edge of canvas, forming a capital T with the body. Both palms facing DOWN at the floor, five normal extended fingers each hand, thumbs forward. No fists. Legs straight and equally weighted, heels about hip-width apart, feet parallel pointing at viewer, flat on same baseline. Normal human proportions, unchanged standard adult male skeleton, no shortening or twisting. Camera dead straight on at mid-body, orthographic, no perspective or foreshortening. Center a single large figure, entire head, BOTH outstretched hands to both fingertips and both soles fully inside the square, a clean margin of 4 to 6 percent around the farthest points. Matte solid very pale cool grey background, no horizon or cast shadows. Even flat neutral studio illumination, accurate albedo colors and crisp shapes, beautiful fine Japanese ink and controlled painterly cel shading like the reference.
Preserve all the final design details of the reference's front view: same short tousled black hair, same horrifically puckered asymmetric face in the portrait with his anatomical LEFT eye (viewer RIGHT) swollen shut, with tightly wrinkled purple grey skin and patches of short blunt black basalt scabs clustered over LEFT brow, cheek, retracted corner of lip exposing a few ordinary teeth and along his neck. Visible RIGHT eye (viewer LEFT) ink black with a tiny red dot pupil. Standard skull and jaw and hands, all deformity only in the skin. Same dark mottled faceted scab patches on exposed forearms down to human fingers. Matte, plain white wristband ONLY on anatomical LEFT wrist (screen RIGHT). Muted mustard knee-above mid-thigh hooded raincoat, hood down behind neck, both sleeves rolled up to elbows exposing the forearms, a single small frayed rip on anatomical left upper sleeve (screen RIGHT), large dark snap buttons, two front pockets, three short white repair stitches on pocket at screen RIGHT. Open front hangs straight with gravity, charcoal grey knit crewneck sweater, dark straight trousers, worn off-white low sneakers. No bag or weapon. This is an ordinary adult wearing real clothes. Keep silhouette and proportions natural, both hands fully visible.
ONLY ONE figure. No additional heads, closeups, layout panels, side or back views, guides, labels, lettering, logos, lines, props, rocks around him. No hunching, no dynamic pose, no arm slope, no A-pose, no action, no bending of wrists, no skeletal damage, no anatomy changes, no long fingers or claws, no shoulder spikes or blood.
```

### Эскиз лица и костюма

Референс — ранний рисунок того же горожанина в дождевике.

```text
Use case: stylized-concept
Asset type: grotesque skin disease design for a common adult civilian enemy in a Japanese action game. Refine the attached first yellow raincoat sheet in a new 3:2 landscape model sheet. SAME ordinary adult man from the reference. Draw three non-overlapping views, extremely clear. Left 32% a large complete head-to-toe almost front three-quarter view taking a threatening natural step, hands low and visible. Middle 26% a smaller complete back view. Right 42% a HUGE lit, high-detail 3/4 face portrait from crown to collarbone filling its entire column facing slightly to viewer left. Subtle contact shadows, plain light grey paper, masterful crisp Japanese horror anime inking and textured painterly cel shading. No text, no decorations.
NON-NEGOTIABLE ANATOMY: leave the standard human skeleton completely untouched. Match a normal Unity Humanoid male with human skull, normal neck, level shoulders, intact human facial landmarks, equal-length arms, normal wrists and hands of five normal-length fingers, straight bones, normal legs, normal elbows and all joints exactly where they should be. Head entirely intact, eyes at the same normal height, normal jaw and bite, upright human proportions. Create intense, OBVIOUS repulsive disfigurement exclusively in the skin, soft tissue and surface texture. Nothing structural or mechanical happens to the skeleton. Make him instantly upsetting and physically ugly, no longer handsome. NOT just darkened makeup or a hairline crack.
Disease design: His living looking skin is being converted in place into uneven black columnar basalt scabs. From his LEFT temple down over his cheek, side of the nose and lips and down the neck (viewer RIGHT in both front images) a massive crescent of deformed skin covers over half the face. Alternating swollen puckered grey-purple flesh ridges and clusters of chunky, closely packed, angular coal-black scab facets with flat broken ends like a basalt shoreline. The scale changes from large, thumb-sized, stepped black scabs to tiny ragged flaking scales at the boundary, with several ugly deep black pockmarks where plugs have fallen out. Confined to the surface of the flesh, shallow relief. Skin is visibly distorted, dry, wrinkled, pulled into deep creases radiating from infected areas. One puffy, encrusted eyelid almost squeezed shut, the other eye horribly wide and unblinking. Two small red pinprick pupils in soot-dark eyes. One corner of the lip is contracted up and stuck into the black crust, exposing a little row of uneven ordinary human teeth on just that side of an otherwise slack mouth; jaw itself intact. Severe, grotesque, asymmetric, unsettling and vacant. Retain some contrasting pale ash human skin, recognizable nose, ear, short messy dark hair. NO mask, no facial split, no skull, no gore. The folds and black scabs continue into the collar and emerge again in uneven banks on BOTH forearms, the backs of five-fingered human hands, darkened nails. This is clearly a condition growing in civilian skin; no black gloves or armour. Hands are normal size.
Costume: muted mustard yellow everyday hooded raincoat from reference with the hood DOWN, pooled behind his neck so the entire head is unobstructed, one torn cloth seam on upper sleeve, grey crewneck sweater, sleeves bunched to elbow, a few clumsy white repair stitches on front patch pocket, dark charcoal trousers, dirty off-white low sneakers. Remove bag. Only one clear unlit matte white ID band on anatomical LEFT wrist (viewer RIGHT front, viewer LEFT rear). No infection on clothing or bracelet. Keep him a normal-sized grounded city pedestrian, one among thousands.
No raised shoulder, abnormal proportions, detached parts, displacement, extra joints or extra eyes. No crystal spikes anywhere, no horns, no huge growths, fantasy mushrooms, jewels, scales of armour, molten lava, tentacles, glowing cracks, fire, stitches on face, blood, weapons, effects, background objects, extra people, logos, watermarks or typography. Prioritize one very readable black patch and truly disturbing facial soft tissue detail.
```
</details>
