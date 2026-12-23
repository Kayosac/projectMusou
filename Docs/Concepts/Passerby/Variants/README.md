# Горожане после пандемии

Четыре самостоятельных варианта [рядового противника](../README.md). У каждого сохранены человеческие пропорции. Болезнь меняет рельеф кожи и стягивает мягкие ткани. Все рисунки даны спереди в Т-позе. Их масштаб в кадре одинаковый, рост персонажей в игре можно выбрать отдельно.

| После пробежки | Мужчина в полосатом поло |
| --- | --- |
| ![Бегунья](01-Runner-T-Front.png) | ![Мужчина в поло](02-Polo-T-Front.png) |
| Корка тянется со лба вниз по переносице. Кожа собирается у внутреннего угла глаза. | Чёрные пластины на шее и подбородке оттягивают нижнюю губу. В кармане остались очки. |
| **Женщина в вязаном кардигане** | **Мужчина в рабочем комбинезоне** |
| ![Женщина в кардигане](03-Cardigan-T-Front.png) | ![Мужчина в комбинезоне](04-Workwear-T-Front.png) |
| Очаги тянутся от виска через переносицу. Одно веко сомкнулось. На кардигане несколько разных пуговиц. | Поражена правая сторона лица. Складки тянутся от щеки по шее к плечу и вдоль руки до кисти. |

## Промпты

Встроенный генератор image_gen. [Референс позы, техники рисунка и фактуры болезни](../Passerby-T-Front.png). Для каждого рисунка использован общий блок, затем описание соответствующего персонажа и общие ограничения.

<details>
<summary>Общий блок</summary>

```text
Use case: stylized-concept
Deliverable: one individual game character model reference, square 1:1, high resolution. Make a completely NEW ordinary civilian afflicted by the same fictional pandemic as the supplied reference. Use the image solely to match strict front T pose, framing, the disease material, and the detailed Japanese dark anime line drawing with textured painterly cel shading. Replace the person, build, face, hairstyle, clothing, and infection pattern completely. No yellow coat, no reuse of the man's facial structure. One single drawing of the new individual.
Front ORTHOGRAPHIC technical T-POSE. Exactly straight-on and symmetrical for modeling. Adult human with a completely normal Unity Humanoid skeleton, neutral straight spine, face upright looking at camera, shoulders level, intact skull, elbows extended, shoulder to elbow to wrist to fingertips perfectly HORIZONTAL on both sides at 90 degrees to torso like the reference. Palms face DOWN towards floor, fingers extended sideways together, five normal fingers each hand, thumbs forward. Both knees straight. Legs slightly apart, feet flat parallel pointing straight at viewer, toes at same height. Frame entire figure from tip of head to soles of shoes AND fingertips on both sides with a small clear margin. One person centered filling a square. No perspective, no foreshortening, no narrative pose, no downsloping A pose. Plain nearly white cool grey background, diffuse soft neutral lighting without cast shadow, sharp material separation and clear readable silhouettes exactly like the reference.
Shared disease: very visibly and grotesquely disfigured human soft tissue, uneven patches of low-relief angular charcoal BLACK scabs like the flat ends of tightly packed short basalt columns, ash violet puckered skin drawn into coarse contracting folds around them, small dark pits where scabs have flaked away, inky dark eyes with tiny dim red points. Disturbing and empty, unresponsive. No gore. Only skin and soft tissue are affected. The skeleton, jaw hinge, eye sockets, all joints and limb lengths are perfectly human. The scabs are embedded in skin only. Include ONE narrow unlit plain white ID band on the character's anatomical LEFT wrist (screen RIGHT). Fabrics slightly rumpled and dirty but recognizably normal, clothes from last week.
```
</details>

<details>
<summary>После пробежки</summary>

```text
This person's design: a lean athletic 28-year-old East Asian adult woman in everyday running clothes, strong calves and narrow shoulders, adult facial proportions, black hair in a high practical messy short ponytail secured with one coral tie, a couple of loose wisps, no bangs blocking the forehead. Faded petrol TEAL athletic zip-up windbreaker with a cream diagonal color block and one thin coral stripe, standing collar, NO hood. Sleeves bunched up to elbows revealing forearms. Black small zip running belt worn at the waist, plain dark graphite track shorts over calf-length black running tights, exposed lower shins, worn light grey running shoes with faded coral laces. No headphones, no brand names.
Her own grotesque signature: a brutal broad central band of short jagged black basalt crusts from hairline down the middle of the forehead branching over the ridge of the nose and BETWEEN the eyes, wrinkling both lids inwards and crushing skin into a knot, one narrowed red eye slit and the other dark open eye with a vermilion point. A puckered upper lip pulled centrally up by the contracting skin, a glimpse of human front teeth, corners of the mouth drooping. Both side cheeks still recognisably hers. Don't repeat the reference's single affected temple. Dense irregular lesions on the backs of both hands and outer forearms; scatter smaller black crusts on exposed ankles. Keep healthy parts of the face young. The contrast between normal exercise clothes and her grotesque face is the point.
```
</details>

<details>
<summary>Мужчина в полосатом поло</summary>

```text
This person's design: big heavyset 52-year-old man, broad neck, visibly overweight, large round belly, thick upper arms, stocky legs, balding crown with short salt-and-pepper hair on the sides, broad full cheeks, heavy eyebrows, a very ordinary dark moustache. He has the build of an unathletic middle-aged dad. Give him a faded brick red short-sleeve cotton polo shirt with fine faded ivory and blue horizontal stripes, chest pocket with a folded pair of reading glasses peeking out, one button undone. Polo over his pronounced belly, untucked. Roomy sand-coloured knee-length chino shorts with belt loops, bare shins, short off-white socks, well-used dark brown leather walking sandals with closed toes. Mundane civilian, no jacket, no hat.
His signature disfigurement is centered LOW on his face. A dense broad fan of tightly clustered blunt black columnar scabs running from the throat up under the chin and across the lower lip. Ropy grey shrivelled skin drags the centre of his lower lip downward so a row of irregular ordinary lower teeth is exposed even though his jaw remains in its socket and his stare is slack. The shape is wider underneath, not a beard. Retain his moustache and recognisable jowls, forehead mostly human, both eyes black with very small vermilion pupil points, lower eyelids drawn down. Dense unbalanced black stony scabs on the bare arms, over knuckles and on one exposed shin. The effect is very physically repellent. Human skeletal proportions unchanged.
```
</details>

<details>
<summary>Женщина в вязаном кардигане</summary>

```text
This person's design: a very recognisable elderly woman about 74, short and slight, fine-boned, long lined face, thin lips. Full cloud of short softly curled silvery-white hair held to one side by two humble dark hairpins. A soft faded plum knit cardigan buttoned down the front with mismatched buttons, sleeves pushed to mid forearms, pale cream collared blouse underneath. An everyday small smooth dark brown handbag on a thin long strap slung diagonally across torso to the side of her hip, no writing. Worn dark sage-blue A-line skirt reaching just BELOW the knees with a subtle repeated muted floral pattern. Slim bare shins, ankle socks and practical black low slip-on walking shoes with flat soles. Modest clothing utterly believable on a real older person. Keep arms fully free. Straight stance like the reference.
Her distinct disease is a wide crooked band ACROSS the eyes from one cheekbone over the nose to the other temple. Grotesquely puckered lids and deeply folded ash flesh contracting horizontally, a broken bank of irregular low dark basalt scabs around both outer eye corners and across nasal bridge, visible as two uneven clusters joined by smaller pits. One eyelid scarred shut and other dragged open with tiny red pinprick, mouth nearly closed but pulled obliquely up at one corner. The pale chin and perfectly recognizable wrinkled mouth remain. This is deformed flesh integrated with her face, never glasses or a mask. Both hands are dark and crusted up from the knuckles, patches of dark angled scabs bite into pale pitted skin in irregular islands on one calf. Strong disfigurement in contrast with soft grandmotherly clothing.
```
</details>

<details>
<summary>Мужчина в рабочем комбинезоне</summary>

```text
This person's design: a tall, wiry adult man in his mid-thirties with dark umber brown skin, prominent cheekbones, short close cropped naturally coiled black hair, faint stubble. He looks exhausted and ordinary, lean with work-strong arms, never a bodybuilder. Wears a light smoke-grey ribbed sleeveless cotton undershirt with a dark sweat line near the round collar, and a pair of sun-faded burnt orange mechanic's coveralls with top half peeled down and the sleeves neatly knotted together over the FRONT of the waist, heavy utility fabric with double stitched knee patches and grease at the hems. No other top or jacket. Dark scuffed lace-up industrial boots. A small faded cerulean cotton rag hanging from a trouser pocket, no tools. Nothing in his hands.
His own very strong disfigurement: a diagonal tide of tightly packed low matte-charcoal angular basal scabs on EXPOSED skin starting from his RIGHT ear (viewer LEFT), pulling the soft cheek back to expose the side teeth on that side, tension furrows in desaturated violet-grey skin. The mass spreads very conspicuously from below that ear down the side of the throat through the collarbone and visible shoulder, then fans in a broad irregular strip along the top of that bare arm to the knuckles. Eye on the affected side stretched unnaturally wide, both eyes otherwise dark with ember pinpoints. Brow, nose and opposite cheek remain recognizably his, short hair. Keep healthy portions of skin richly brown. A few smaller low lesions on opposite hand. No geometric black tattoo. Create tactile sickened skin with puckering, scab edges and little pitted depressions where chunks have fallen off. Normal arm silhouettes, no spikes, no change to bone structure.
```
</details>

<details>
<summary>Общие ограничения</summary>

```text
Avoid any other figure, insets, borders, scenery, typography, logos, weapons, uniforms of war, fantasy costume, masks, gloves, exposed skeleton, wounds, blood, spikes, crystals protruding in silhouette, fungus, armor, mutation of bones or joints, additional eyes or limbs, zombie pose, crossed feet, bent wrists and cropped fingertips. All four extremities fully inside frame.
```
</details>
