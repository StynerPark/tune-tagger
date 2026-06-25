# TuneTagger for BugsMusic

> Built with assistance from OpenAI Codex.  
> OpenAI Codex의 도움을 받아 제작되었습니다.

TuneTagger for BugsMusic is a portable Windows tag editor that fetches Bugs Music album metadata, cover art, plain lyrics, and synced lyrics for local music files.
TuneTagger for BugsMusic은 로컬 음악 파일에 Bugs Music 앨범 정보, 커버, 일반 가사, 동기 가사를 입히는 Windows 포터블 태그 도구입니다.

> This project is an unofficial personal tool and is not affiliated with Bugs Music.  
> 이 프로젝트는 Bugs Music 공식 프로그램이 아니며 Bugs Music과 제휴되어 있지 않은 개인 제작 도구입니다.

## Features / 기능

- Drag audio files or album folders into the app.
- 음악 파일 또는 앨범 폴더를 앱에 드래그해서 불러옵니다.

- Search Bugs Music by album title, track title, or album ID.
- 앨범명, 곡명, 앨범 ID로 Bugs Music 정보를 검색합니다.

- Preview Bugs album covers from search results.
- 검색 결과별 Bugs 앨범 커버를 미리 확인합니다.

- The first search result is selected automatically for faster album loading.
- 검색 결과의 첫 번째 항목이 자동 선택되어 앨범 불러오기 절차가 줄어듭니다.

- Detect album folders from dragged files, album folders, and single-album artist folders.
- 파일, 앨범 폴더, 단일 앨범이 들어 있는 가수 폴더에서 앨범명을 자동 감지합니다.

- Ask for manual input when a dragged artist folder contains multiple albums.
- 드래그한 가수 폴더에 여러 앨범이 있으면 직접 검색어 입력을 안내합니다.

- Replace the current file list when files or folders are dragged in.
- 파일이나 폴더를 새로 드래그하면 기존 목록을 비우고 새 앨범 기준으로 교체합니다.

- Match local files to Bugs tracks by tag track number, filename track number, and title similarity.
- 태그 트랙 번호, 파일명 트랙 번호, 제목 유사도를 기준으로 로컬 파일과 Bugs 트랙을 매칭합니다.

- Handle normal and instrumental tracks separately, such as `01. Title` and `02. Title (Inst.)`.
- `01. 제목`, `02. 제목 (Inst.)` 같은 일반곡/Inst. 구성을 서로 밀리지 않게 매칭합니다.

- Manually adjust matching by dragging file names in the right track list.
- 오른쪽 트랙 목록에서 파일명을 드래그해 수동으로 매칭 위치를 조정할 수 있습니다.

- Apply album metadata, track metadata, cover art, plain lyrics, synced lyrics, and LRC files.
- 앨범 정보, 트랙 정보, 커버, 일반 가사, 동기 가사, LRC 파일을 일괄 적용합니다.

- Save synced lyrics to the `LYRICS` tag and plain lyrics to the `UNSYNCEDLYRICS` tag.
- 동기 가사는 `LYRICS` 태그에, 일반 가사는 `UNSYNCEDLYRICS` 태그에 저장합니다.

- Clear tags from the listed local files.
- 목록에 있는 로컬 파일의 태그를 초기화할 수 있습니다.

## Button Guide / 버튼 설명

- `파일 추가` / `Add Files`: Add local audio files.
- `파일 추가`: 로컬 음악 파일을 추가합니다.

- `폴더 추가` / `Add Folder`: Add audio files from a folder and its subfolders.
- `폴더 추가`: 폴더와 하위 폴더의 음악 파일을 추가합니다.

- `목록 비우기` / `Clear List`: Remove files from the app list only.
- `목록 비우기`: 앱 목록에서만 파일을 제거합니다.

- `Tag 초기화` / `Clear Tags`: Remove metadata from the listed files.
- `Tag 초기화`: 목록 파일의 태그 정보를 지웁니다.

- `앨범 검색` / `Album Search`: Search Bugs Music by album keyword.
- `앨범 검색`: 앨범명 기준으로 Bugs Music을 검색합니다.

- `곡명 검색` / `Track Search`: Search Bugs Music by track keyword.
- `곡명 검색`: 곡명 기준으로 Bugs Music을 검색합니다.

- `앨범 ID` / `Album ID`: Load a Bugs album directly by album ID.
- `앨범 ID`: Bugs 앨범 ID로 직접 검색합니다.

- `선택 앨범 불러오기` / `Load Selected Album`: Load tracks and metadata from the selected search result.
- `선택 앨범 불러오기`: 선택된 검색 결과의 트랙과 정보를 불러옵니다.

- `자동 매칭` / `Auto Match`: Match local files to album tracks automatically.
- `자동 매칭`: 로컬 파일을 앨범 트랙에 자동 연결합니다.

- `선택 연결` / `Link Selected`: Manually link the selected local file and selected album track.
- `선택 연결`: 선택한 로컬 파일과 앨범 트랙을 수동 연결합니다.

- `연결 해제` / `Unlink`: Remove the selected match.
- `연결 해제`: 선택한 매칭을 해제합니다.

- `일괄 적용` / `Apply All`: Write metadata, cover art, lyrics, and LRC files to matched files.
- `일괄 적용`: 매칭된 파일에 태그, 커버, 가사, LRC 파일을 일괄 적용합니다.

## Build / 빌드

Requirements:
필요 환경:

- Windows
- .NET 8 SDK

```powershell
dotnet publish .\TuneTagger.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o publish
```

Portable package:
포터블 패키지:

```powershell
.\build-portable.ps1
```

## License / 라이선스

MIT License  
MIT 라이선스
