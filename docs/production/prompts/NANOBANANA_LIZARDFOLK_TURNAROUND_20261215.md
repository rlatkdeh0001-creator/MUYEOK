# 나노바나나 프롬프트: 도마뱀족 소녀 3면도 (Tripo3D 입력용)

- 작성: 무역클로드, 2026-12-15
- 사용자 요청: "우리가 만든 도마뱀을 저렇게 바꾸고 트리포3D에넣을수있게 나노바나나3d에 요구하는 프롬프트를 짜보자"
- 스타일 출처: 사용자의 `도트스프라이트용.txt`. 3D로 만들기 쉬운 부분만 남기고, 자세·구도·외곽선은 3D 변환용으로 바꿨다.
- 참고 그림: 사용자 그림 `lizardman_pose_v2_01.png`, `_02.png`, 정면 그림. Nano Banana에 함께 올린다.

## 쓰는 순서
1. **정면을 먼저 뽑는다**(프롬프트 A). 마음에 드는 한 장이 나올 때까지 뽑는다.
2. 고른 정면 그림을 **같이 올리고** 옆·뒤를 뽑는다(프롬프트 B, C). 같은 캐릭터로 맞추기 위해서다.
3. Tripo3D의 **Multiview**에 정면, 왼쪽, 뒤, 오른쪽(오른쪽은 왼쪽을 좌우 반전해도 된다)을 넣는다.
4. 게임에 넣을 결과는 Tripo **유료 요금제**로 뽑는다(무료 결과는 권리가 Tripo에 있다). 품질만 보는 시험은 무료로 해도 된다.

---

## 공통 블록 (A, B, C 앞에 모두 붙인다)

```
Use the attached images as the character reference: a lizardfolk girl.
This image will be used as INPUT FOR AI IMAGE-TO-3D MODEL GENERATION (Tripo3D). Clarity of shape matters more than drama.

CHARACTER (keep exactly):
- slim young girl, long straight green hair down to the waist, a small green fin-shaped crest on top of the head, one small ahoge strand
- large amber/golden anime eyes, small nose, small mouth, calm slightly confident expression
- brown leather breastplate with rounded leather shoulder guards
- cream short-sleeve shirt under the armor, cream tunic skirt to mid-thigh
- red cloth sash at the waist with a hanging red cloth panel showing a small gold dragon emblem
- beige pants, tall brown leather boots with cuffs, brown leather bracers on both forearms
- a green scaled lizard tail from the lower back, lighter yellow-green belly scales, tail tip reaching near the ground
- NO sword, NO scabbard, NO shield, NO weapon of any kind. Both hands empty and open.

STYLE (3D-friendly version of a 2000s anime x Western-cartoon hybrid):
- anime face with large expressive eyes and thick upper eyelashes
- slightly long, slim cartoon limbs and slightly oversized boots, but NOT chibi and NOT extreme
- hair built from a few LARGE, clearly separated sculpted clumps with pointed tips; no individual strands
- clothing as simple large shapes; minimal folds; no small trims, no lace, no tiny jewelry
- flat clean colors, limited palette, clearly separated color areas
- VERY THIN or no outlines (outlines will be added later by a 3D shader)
- flat even lighting, almost no shading; no cast shadows, no rim light, no glow

TURNAROUND RULES:
- full body, head to toe, nothing cropped, including the whole tail and both boots
- neutral A-pose: standing straight, feet shoulder-width apart, arms held down and out about 30 degrees from the body, fingers relaxed and separated, palms facing the body
- arms, hands and tail must NOT overlap or hide the body; leave clear empty space between arms and torso and between the legs
- hair must not cover the arms or merge into the shoulders; keep a visible gap
- orthographic-looking camera at chest height, no perspective distortion, no tilt
- plain pure white background, nothing else in the image
- single character only, centered, same scale in every view
```

## A. 정면

```
[공통 블록]

VIEW: FRONT VIEW. The character faces the camera directly, body and head perfectly frontal and symmetrical.
The tail is visible curving out to one side behind the legs so its shape can be read.
```

## B. 왼쪽 옆 (정면 그림을 함께 올린다)

```
[공통 블록]

The attached front-view image is the master design. Match it exactly: same face, hair clumps, colors, outfit, proportions and scale.

VIEW: LEFT SIDE VIEW (true 90-degree profile, character facing to the left of the image).
Arms slightly forward of the body line so they don't hide the torso; the tail is clearly visible extending from the lower back toward the ground.
```

## C. 뒤 (정면 그림을 함께 올린다)

```
[공통 블록]

The attached front-view image is the master design. Match it exactly: same hair clumps, colors, outfit, proportions and scale.

VIEW: BACK VIEW (camera directly behind the character).
Show the back of the hair as large clumps, the back of the armor, the knot of the red sash, and where the tail attaches to the lower back.
```

## 부정 프롬프트 (모든 뷰)

```
dynamic pose, action pose, contrapposto, tilted head, T-pose with arms straight up, arms crossing the body, hands on hips, hands behind back,
perspective distortion, foreshortening, low angle, high angle, cropped head, cropped feet, cropped tail,
sword, scabbard, shield, weapon, bag, extra props,
thick black outlines, heavy cel shadows, gradients, glow, rim light, cast shadow on the floor, dramatic lighting,
detailed hair strands, hair covering arms, hair fused with shoulders, flowing fabric, wind effect,
background, scenery, text, logo, watermark, multiple characters, sticker graphics, stars, speed lines,
chibi, giant head, realistic anatomy, photorealistic, pixel art, painterly
```

## 확인할 것 (Tripo에 넣기 전에)
- [ ] 세 장의 얼굴, 머리 덩어리, 색이 같은가
- [ ] 팔과 몸, 다리 사이에 빈틈이 있는가 (붙어 있으면 3D에서 한 덩어리가 된다)
- [ ] 머리카락이 어깨와 떨어져 있는가
- [ ] 꼬리가 몸에서 어디로 나오는지 옆과 뒤에서 보이는가
- [ ] 배경이 순백이고 그림자가 없는가
