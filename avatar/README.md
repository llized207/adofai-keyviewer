# 버츄얼 파일 만들기

[한국어](#한국어) · [English](#english)

## 한국어

ADOFAI KeyViewer의 **버츄얼**에 자기 캐릭터를 넣는 방법이에요. 그림만 준비하면 되고, 움직임(고개·눈 깜빡임·표정·머리카락 흔들림)은 모드가 해요.

### 순서

1. 아래 [필요한 그림](#필요한-그림)을 투명 배경 PNG로 준비해요. 자리는 [안내 그림](guide.png)에 맞춰요.
2. [`avatar-maker.html`](avatar-maker.html)을 열고 오른쪽 위 **Download raw file**로 내려받아서 브라우저로 열어요.
3. 그림을 고르고 **만들기**를 누르면 `avatar.html`이 저장돼요. 그림은 컴퓨터 밖으로 나가지 않아요.
4. 게임에서 **Ctrl+F10 → 표시 → 실험적 기능**을 켜요.
5. 키뷰어 편집 창(F9)의 빈 곳을 오른쪽 클릭 → **버츄얼 추가 (파일 고르기)** → `avatar.html`을 골라요.

### 필요한 그림

| 이름 | 크기 (px) | 무엇 | 꼭 필요한가요 |
|---|---|---|---|
| `head` | 1024×704 | 머리·머리카락·귀·얼굴. **눈·속눈썹·입은 지우고** 살색으로 채워요 | 네 |
| `body` | 1024×1536 | 목부터 발까지 | 네 |
| `il` | 92×116 | 그림에서 왼쪽에 있는 눈동자 | 네 |
| `ir` | 92×116 | 그림에서 오른쪽에 있는 눈동자 | 없으면 `il`을 써요 |
| `fill` | 1024×704 | 목 뒤로 보이는 머리카락. 고개를 움직일 때 생기는 빈틈을 가려요 | 없어도 돼요 |
| `mask` | 1024×704 | 몸보다 앞에 나와야 하는 턱 부분을 칠한 그림. 색은 상관없고 투명도만 봐요 | 없으면 기본 모양 |

- `head`, `body`, `fill`, `mask`는 **왼쪽 위 모서리가 같은 자리**예요. 한 캔버스(1024×1536)에 다 그린 다음, 머리 쪽 레이어만 위에서 704px까지 잘라 저장하면 편해요.
- 뒤에서부터 `head` → `fill` → `body` → 턱(`head`에서 `mask` 안쪽) → 눈·입 순서로 겹쳐요.
- 바깥 외곽선은 검정에 가까운 어두운 색이 제일 깔끔하게 나와요.

### 자리

![자리 안내](guide.png)

| 부위 | 자리 (왼쪽 위가 0, 0) |
|---|---|
| 눈동자 가운데 | 왼쪽 (404, 520), 오른쪽 (591, 520) |
| 눈이 보이는 곳 | 왼쪽 x 332–470, 오른쪽 x 530–629, y 466–590 |
| 속눈썹 | 왼쪽 x 321–454, 오른쪽 x 541–662. 뜨면 y 494, 감으면 y 540쯤 |
| 입 | (495, 576) |
| 볼터치 | (376, 580), (594, 581) |
| 턱 가리개 | x 335–627, y 539–629쯤 |
| 고개가 도는 점 | (505, 628) |
| 화면에 나오는 곳 | 전신 x 130–890, y 95–1470 · 상반신 y 95–900 · 얼굴 x 145–875, y 100–715 |

이 자리는 모드 안에 정해져 있어서 못 옮겨요. **그림을 자리에 맞춰야 해요.** 속눈썹·흰자·입·볼터치의 모양과 색도 모드가 그려서 못 바꿔요.

### 저절로 흔들리는 곳

- **귀**: y 325보다 위, 가운데(x 518)에서 양옆으로 75px 넘게 떨어진 곳
- **옆머리**: y 430보다 아래, 가운데(x 505)에서 120px 넘게 떨어진 곳
- **치마 끝**: y 960–1110, 가운데에서 60px 넘게 떨어진 곳
- y 1150보다 아래(발)는 안 움직여요

### 파일 형식 (직접 만들 때)

`.html` 글자 파일(UTF-8, 40MB 미만) 안에 여섯 그림이 base64로 들어 있으면 돼요. 모드는 이 부분만 읽고, 페이지의 나머지 코드는 실행하지 않아요.

```html
<script>
const TEX={"head":"data:image/png;base64,...","body":"data:image/png;base64,...","fill":"data:image/png;base64,...","il":"data:image/png;base64,...","ir":"data:image/png;base64,...","mask":"data:image/png;base64,..."};
</script>
```

- 이름 여섯 개가 **모두** 있어야 해요. 안 쓰는 `fill`은 1024×704 투명 그림을 넣어요.
- 이름과 그림 주소는 큰따옴표로 감싸고, `:` 뒤에는 아무것도 없거나 한 칸만 띄어요.
- PNG와 WebP를 읽어요. JPG는 안 돼요.
- `head`·`mask`가 1024×704, `body`가 1024×1536이 아니면 안 열려요.

### 안 될 때

- **"이 모드가 읽을 수 있는 버츄얼 파일이 아니에요"**: 여섯 그림 중 빠진 게 있거나, 크기가 다르거나, JPG예요.
- **추가 메뉴에 버츄얼이 없어요**: 실험적 기능이 꺼져 있어요.
- Live2D(`.moc3`)와 VRM 파일은 안 돼요.

캐릭터는 프리셋 파일 안에 같이 저장돼요. 프리셋을 나눠 주면 캐릭터 그림도 같이 가니, 직접 그렸거나 써도 된다고 허락받은 그림만 넣어 주세요.

---

## English

How to use your own character as an **avatar** in ADOFAI KeyViewer. You only prepare images. The mod does the movement: head turns, blinking, expressions and hair sway.

### Steps

1. Prepare the [images below](#images) as PNGs with a transparent background, lined up with the [guide image](guide.png).
2. Open [`avatar-maker.html`](avatar-maker.html), press **Download raw file** at the top right, and open the downloaded file in a browser.
3. Pick your images and press **Make file** to save `avatar.html`. Your images never leave your computer.
4. In the game, turn on **Ctrl+F10 → Display → Experimental features**.
5. In the key viewer editor (F9), right-click an empty spot → **Add avatar (pick a file)** → choose `avatar.html`.

### Images

| Name | Size (px) | What it is | Required |
|---|---|---|---|
| `head` | 1024×704 | Head, hair, ears and face. **Erase the eyes, lashes and mouth** and fill them with skin color | Yes |
| `body` | 1024×1536 | From the neck to the feet | Yes |
| `il` | 92×116 | The iris on the left side of the picture | Yes |
| `ir` | 92×116 | The iris on the right side of the picture | Uses `il` if missing |
| `fill` | 1024×704 | Hair seen behind the neck. Hides gaps when the head moves | Optional |
| `mask` | 1024×704 | Marks the chin area that must appear in front of the body. Only its transparency matters | Default shape if missing |

- `head`, `body`, `fill` and `mask` **share the same top-left corner**. It is easiest to draw everything on one 1024×1536 canvas, then save the head layers cropped to the top 704 px.
- Drawing order from the back: `head` → `fill` → `body` → chin (the part of `head` inside `mask`) → eyes and mouth.
- Outlines look cleanest in a dark, near-black color.

### Positions

See the [guide image](guide.png). The origin (0, 0) is the top-left corner.

| Part | Position |
|---|---|
| Iris centers | Left (404, 520), right (591, 520) |
| Visible eye area | Left x 332–470, right x 530–629, y 466–590 |
| Lashes | Left x 321–454, right x 541–662. About y 494 when open, y 540 when closed |
| Mouth | (495, 576) |
| Blush | (376, 580), (594, 581) |
| Chin mask | About x 335–627, y 539–629 |
| Head pivot | (505, 628) |
| Shown area | Full body x 130–890, y 95–1470 · Upper body y 95–900 · Face x 145–875, y 100–715 |

These positions are fixed in the mod, so **fit your drawing to them**. The mod also draws the lashes, eye whites, mouth and blush, so their shape and color cannot be changed.

### Parts that sway

- **Ears**: above y 325 and more than 75 px from the center (x 518)
- **Side hair**: below y 430 and more than 120 px from the center (x 505)
- **Skirt edge**: y 960–1110 and more than 60 px from the center
- Everything below y 1150 (the feet) stays still

### File format (if you build it yourself)

The file is `.html` text (UTF-8, under 40 MB) containing the six images as base64. The mod reads only this part and does not run any other code in the page.

```html
<script>
const TEX={"head":"data:image/png;base64,...","body":"data:image/png;base64,...","fill":"data:image/png;base64,...","il":"data:image/png;base64,...","ir":"data:image/png;base64,...","mask":"data:image/png;base64,..."};
</script>
```

- All six names must be present. For an unused `fill`, put in a transparent 1024×704 image.
- Put the names and image data in double quotes, with nothing or a single space after `:`.
- PNG and WebP work. JPG does not.
- The file is refused unless `head` and `mask` are 1024×704 and `body` is 1024×1536.

### Troubleshooting

- **"This mod can't read that avatar file"**: an image is missing, has the wrong size, or is a JPG.
- **No avatar entry in the add menu**: Experimental features are off.
- Live2D (`.moc3`) and VRM files do not work.

The character is saved inside the preset file. Anyone you share the preset with also gets the images, so only use art you drew or have permission to use.
