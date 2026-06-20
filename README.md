# TuneTagger for BugsMusic

> Built with assistance from OpenAI Codex.  
> OpenAI Codex의 도움을 받아 제작되었습니다.

Bugs Music 기반으로 로컬 음악 파일의 태그, 앨범 정보, 커버, 일반 가사, 동기 가사를 일괄 적용하는 Windows 포터블 태그 도구입니다.

A portable Windows tag tool for applying Bugs Music metadata, album art, lyrics, and synced lyrics to local audio files.

Bugs Music 검색 결과를 이용해 로컬 음악 파일의 태그, 앨범아트, 일반 가사, 동기 가사를 한 번에 정리할 수 있는 개인용 포터블 도구입니다.

> 이 프로젝트는 Bugs Music의 공식 프로그램이 아니며, Bugs Music과 제휴되어 있지 않은 개인용 비공식 도구입니다.  
> This project is an unofficial personal tool and is not affiliated with Bugs Music.

## 주요 기능

- 음악 파일 드래그 앤 드롭
- Bugs Music 앨범명 / 곡명 / 앨범 ID 검색
- 검색 결과별 앨범 커버 미리보기
- 로컬 파일과 Bugs 트랙 자동 매칭
- 오른쪽 트랙 목록에서 파일명 드래그로 수동 매칭 조정
- FLAC/MP3/M4A/WAV/OGG 태그 읽기 및 적용
- 앨범 정보, 트랙 정보, 커버 이미지 적용
- `LYRICS` 태그에 동기 가사 저장
- `UNSYNCEDLYRICS` 태그에 일반 가사 저장
- 동기 가사 `.lrc` 파일 자동 생성
- 목록 파일 전체 Tag 초기화
- 별도 설치 없이 실행 가능한 Windows 포터블 배포

## Features

- Drag and drop local audio files
- Search Bugs Music by album, track title, or album ID
- Preview album covers from search results
- Automatically match local files with Bugs track lists
- Manually adjust matching by dragging file names in the track list
- Apply album metadata, track metadata, cover art, lyrics, and synced lyrics
- Save synced lyrics to the `LYRICS` tag and `.lrc` files
- Save plain lyrics to the `UNSYNCEDLYRICS` tag
- Clear all tags from listed files
- Portable Windows release

## 사용 방법

1. `TuneTagger.exe`를 실행합니다.
2. 왼쪽 목록에 음악 파일 또는 폴더를 드래그합니다.
3. 가운데에서 앨범명, 곡명, 앨범 ID로 Bugs Music 정보를 검색합니다.
4. 검색 결과와 커버를 확인한 뒤 `선택 앨범 불러오기`를 누릅니다.
5. 오른쪽 트랙 목록에서 파일 매칭을 확인하고 필요하면 파일명을 드래그해 위치를 바꿉니다.
6. `일괄 적용`을 눌러 태그와 가사를 적용합니다.

## Build

Requirements:

- Windows
- .NET 8 SDK

```powershell
dotnet publish TuneTagger.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o publish
```

The portable files will be generated in the `publish` folder.

## License

MIT License
