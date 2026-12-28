<div align="center">

<img src="banner.svg" alt="WuWaClearView Banner" width="100%" />

<br />

<h3>명조(Wuthering Waves) 네이티브 DirectX 12 근접 투명화 제거 플러그인 (WuWaClearView)</h3>

<p>
  <strong>단일 EXE 원클릭 설치 · 네이티브 DX12 + DLSS 프레임 생성 유지 · DXIL 디스크 캐시 · 강화 화면 가림 자동 방지</strong>
</p>

<p>
  <a href="https://github.com/deegrinde-rgb/WuWaClearView/actions/workflows/ci.yml">
    <img src="https://img.shields.io/github/actions/workflow/status/deegrinde-rgb/WuWaClearView/ci.yml?branch=main&style=for-the-badge&logo=githubactions&label=CI%20Build%20%26%2019%20Tests" alt="CI Build" />
  </a>
  <a href="../LICENSE">
    <img src="https://img.shields.io/badge/License-GPL--3.0--only-38BDF8?style=for-the-badge&logo=gnu" alt="GPL-3.0-only" />
  </a>
  <img src="https://img.shields.io/badge/DirectX-12%20Native-34D399?style=for-the-badge&logo=microsoft" alt="DirectX 12" />
  <img src="https://img.shields.io/badge/Platform-Windows%20x64-60A5FA?style=for-the-badge&logo=windows" alt="Windows x64" />
</p>

<p>
  <a href="../README.md">简体中文</a> · <a href="README_ZH_TW.md">繁體中文</a> · <a href="../README_EN.md">English</a> · <a href="README_JA.md">日本語</a> · <strong>한국어</strong>
</p>

</div>

---

## 🌟 소개

**WuWaClearView**는 오픈소스 프로젝트 [WuwaTFR v1.2.2](https://github.com/wuwatfr/wuthering-waves-transparency-filter-remover) (`GPL-3.0-only`)를 기반으로 대폭 확장·개선한 *명조(Wuthering Waves)* 전용 **네이티브 DirectX 12 근접 투명화(디더링) 제거 플러그인 및 원클릭 설치 도구**입니다.

DX11 강제 다운그레이드로 인해 DLSS 3 프레임 생성이 비활성화되고 프레임이 급락하는 기존 스킨 로더 방식과 달리, **네이티브 DirectX 12와 DLSS 풀프레임을 그대로 유지**하면서 카메라 근접 투명화를 깔끔하게 제거합니다.

## ✨ 핵심 기능

1. **무설치·단일 EXE 원클릭 배포**: 압축 해제, `.NET` 런타임 설치, 수동 DLL 복사 과정 없이 단일 `.exe` 실행만으로 게임 폴더 자동 탐지, 네이티브 DX12 복원, 공식 `reshade.me`에서 ReShade (`Full Add-on Support`) 자동 다운로드 및 `ReShade64.dll` 추출까지 모두 자동 처리합니다.
2. **영구 DXIL 디스크 캐시 (`DiskShaderCache`)**: 공식 `IDxcValidator` 서명 검증을 통과한 셰이더를 `%LOCALAPPDATA%\WuWaClearView\cache`에 원자적으로 저장(FNV-1a 무결성 검증)하여 재실행 시 반복 컴파일 스터터링을 제거합니다.
3. **캐릭터/무기 강화 메뉴 자동 일시 중지 (`MenuSceneTracker`)**: LGUI 메뉴 UI 영역을 8프레임 디바운스로 정밀 판별해 강화 화면에서 캐릭터 모델이 무기 클로즈업을 가리는 문제를 해결합니다.
4. **2단계 클리핑 방지 실시간 전환 (`F9`)**: 재시작 없이 **완전 불투명 (`1.0`)** / **부드러운 클리핑 방지 (`0.5`)** / **끄기(순정)** 를 밀리초 단위로 전환할 수 있습니다.
5. **원클릭 포토 모드 (`F8`) & 토스트 알림**: `F8` 한 번으로 완전 불투명 + 우측 하단 UID 숨김 + 수중 왜곡 제거를 일괄 적용하고, 다시 누르면 이전 설정으로 복귀합니다.
6. **경량 화질 필터 & 원클릭 순정 복귀(보관함)**: 외부 의존성 없는 경량 선명화/투명감 `.fx` 셰이더를 내장하며, 대형 업데이트 전 원클릭으로 순정 상태로 안전하게 격리·복구할 수 있습니다.

## 🚀 빠른 시작

1. [Releases 최신 버전](https://github.com/deegrinde-rgb/WuWaClearView/releases/latest)에서 **`WuWaClearView-Setup-v1.2.0.exe`** 를 다운로드합니다.
2. 더블클릭으로 실행한 뒤 **「一键安装并生效」(원클릭 설치)** 버튼을 클릭합니다.
3. 평소처럼 공식 런처로 *명조*를 실행하면 즉시 적용됩니다.

## 🎮 인게임 단축키

| 기본 키 | 기능 |
| :---: | :--- |
| **`F8`** | 포토 모드 일괄 토글 (완전 불투명 + UID 숨김 + 수중 왜곡 제거) |
| **`F9`** | 투명화 제거 단계 순환 (`완전 불투명 1.0` → `부드러운 방지 0.5` → `끄기`) |
| **`F10`** | 우측 하단 UID 숨김 개별 토글 |
| **`F7`** | 수중 모자이크/왜곡 제거 개별 토글 |
| **`Home`** | ReShade 오버레이 패널 열기 / 닫기 |

## ⚠️ 안내 및 라이선스

- 본 프로젝트는 표준 DirectX 12 / ReShade 렌더링 파이프라인 콜백 계층에서만 동작하며, **메모리 읽기/쓰기나 안티치트 우회 코드를 전혀 포함하지 않습니다**. 커뮤니티에 스크린샷을 공유할 때는 `F10` 등으로 UID를 가리는 것을 권장합니다.
- [WuwaTFR](https://github.com/wuwatfr/wuthering-waves-transparency-filter-remover)의 파생 저작물로서 **GNU General Public License v3.0 only (`GPL-3.0-only`)** 라이선스를 따릅니다 ([`LICENSE`](../LICENSE), [`NOTICE`](../NOTICE)).
