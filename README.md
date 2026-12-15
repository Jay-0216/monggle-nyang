# 몽글냥 🐾

윈도우 바탕화면에서 키우는 작고 귀여운 픽셀아트 고양이예요.

![몽글냥 도트 그림](docs/sprites.png)

## 할 수 있는 것

**바탕화면에서**
- 컴퓨터를 켜면 자동으로 나타나서 혼자 걸어 다니고, 앉고, 낮잠도 자요.
- 마우스로 잡아서 옮기거나 던질 수 있어요. 창 위에 올려 두면 그 창 위를 걸어 다니고, 창을 움직이면 같이 따라가요.
- 클릭하면 하트, 야옹, 점프, 골골송, 빙글빙글 등 여러 가지로 반응해요. 너무 많이 누르면 삐져요.
- 카톡이나 디스코드처럼 작업 표시줄이 깜빡이거나 Windows 알림이 뜨면 귀를 쫑긋 세워요.
- 게임이나 영상을 전체 화면으로 보면 방해되지 않게 잠깐 숨어요.
- 더블클릭하면 돌보기 창이 열리고, 오른쪽 클릭하면 바로 밥을 주거나 놀아 줄 수 있어요.

**돌보기 창**
- 다마고치처럼 포만감, 기분, 청결, 에너지가 시간이 지나면 줄어요. 난이도(쉬움, 보통, 어려움)에 따라 줄어드는 속도가 달라요.
- 밥 주기(사료, 생선, 츄르), 놀아주기(털실 공, 낚싯대), 목욕, 재우기.
- 돌보거나 잘 키우면 코인이 생겨요. 코인으로 옷(모자, 안경, 목걸이 등 12가지)을 사요.
- 도감에서 품종 8가지(치즈냥, 고등어냥, 삼색냥, 턱시도냥, 까망냥, 하양냥, 샴냥, 러시안블루)를 모으고 털옷을 바꿔요.
- 친구 펫 탭에서 다른 사람이 공유한 펫을 구경하고, 수집하고, 내 바탕화면에 놀러 오게 할 수 있어요.

## 설치

1. [Releases](https://github.com/Jay-0216/monggle-nyang/releases)에서 `MonggleNyang.zip`을 받아 원하는 폴더에 풀어요.
2. `MonggleNyang.exe`를 실행해요. 끝!

- Windows 10, 11에 들어 있는 .NET Framework 4.8로 돌아가서 따로 설치할 게 없어요.
- 처음 실행할 때 "Windows의 PC 보호" 창이 뜨면 **추가 정보 → 실행**을 눌러 주세요.
- 저장 파일은 `%AppData%\MonggleNyang\save.json`에 있어요.

## 펫 공유 (서버 없음)

이 저장소의 [`pets`](pets) 폴더가 모두의 펫 목록이에요.

- **구경**: 앱이 `pets` 폴더의 json 파일들을 읽어서 보여줘요. 로그인 필요 없어요.
- **공유**: 처음 한 번 GitHub로 로그인하면, 그다음부터는 **원터치 공유** 버튼 하나로 내 펫 파일이 담긴 풀 리퀘스트가 이 저장소에 올라가요. 저장소 주인이 합치면 목록에 나타나요. (저장소 주인이 공유하면 바로 올라가요.)
- 공유된 파일은 [펫 공유 확인](.github/workflows/validate-pets.yml) 작업이 자동으로 형식을 확인해요.

펫 파일 모양:

```json
{
  "id": "내아이디-20261215120000",
  "name": "보리",
  "owner": "내아이디",
  "message": "삼색냥 보리예요!",
  "species": "cat",
  "breed": "calico",
  "outfit": { "head": "flower", "face": "", "neck": "bell" },
  "created": "2026-12-15"
}
```

### 공유 로그인 설정 (저장소 주인만, 선택)

기본으로는 로그인할 때 GitHub 토큰을 만들어 붙여 넣어요. 코드만 입력하면 되는 더 쉬운 로그인을 쓰려면:

1. GitHub **Settings → Developer settings → OAuth Apps → New OAuth App**
2. 이름 `몽글냥`, Homepage URL과 Callback URL은 이 저장소 주소로 넣어요.
3. 만든 뒤 **Enable Device Flow**를 체크해요.
4. 나온 **Client ID**를 [`src/MonggleNyang/GitHub.cs`](src/MonggleNyang/GitHub.cs)의 `ClientId`에 넣고 다시 빌드해요. (Client ID는 비밀번호가 아니라서 코드에 넣어도 괜찮아요.)

## 직접 빌드하기

```
dotnet build src/MonggleNyang/MonggleNyang.csproj -c Release
```

`main`에 올리면 GitHub Actions가 Windows에서 빌드하고, `v1.0.0`처럼 태그를 올리면 Releases에 실행 파일을 올려줘요.

## 구조

| 파일 | 하는 일 |
| --- | --- |
| `Art.cs` | 고양이 도트 그림 (품종, 옷, 표정을 코드로 그려요) |
| `PetWindow.cs` | 바탕화면 펫: 걷기, 드래그, 창 위 올라가기, 클릭 반응 |
| `Notifications.cs` | 알림 감지 (귀 쫑긋) |
| `GameState.cs` | 수치, 난이도, 코인, 저장 |
| `CareForm.cs` | 돌보기 창 (내 펫, 옷장, 도감, 친구 펫, 설정) |
| `GitHub.cs` | 펫 목록 구경과 원터치 공유 |
| `Sound.cs` | 효과음 합성 (야옹, 골골, 냠냠...) |

새 동물을 추가할 때는 `Art.cs`의 `Look.Species`를 기준으로 그리는 부분을 늘리면 돼요.

## 라이선스

- 코드와 그림: MIT
- 글꼴: [갈무리](https://github.com/quiple/galmuri) (SIL Open Font License 1.1, `src/MonggleNyang/Assets/Galmuri-OFL.md`)
