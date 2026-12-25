# 자동화 테스트 스위트와 유지보수 기준

Task 019에서 기존 728개 사례의 Setup, Assert와 실행 경로를 분석한 기록이다. 테스트 수 감소를 목표로 하지 않는다. 실제 게임 규칙, 과거 결함과 실패 위험을 구분해 검증하고, 실행에 필요하지 않은 계측 비용과 중복 유지보수를 줄이는 것이 목적이다.

## 구조와 집계 기준

테스트는 `Assets/_DimensionTraveler/Tests/`에 있다. EditMode와 PlayMode는 각각 `DimensionTraveler.EditMode.Tests`, `DimensionTraveler.PlayMode.Tests` 어셈블리다. 실제 발견된 실행 사례를 센다. `[TestCase]`와 `[ValueSource]`의 각 입력은 별도 사례이며, 테스트 메서드 수와 다르다.

| 구분 | 정리 전 | 정리 후 |
| --- | ---: | ---: |
| EditMode 실행 사례 | 353 | 353 |
| PlayMode 실행 사례 | 375 | 375 |
| 전체 실행 사례 | 728 | 728 |
| 테스트가 있는 파일 | 42 | 42 |
| 테스트 메서드 | 374 | 373 |
| 보조 C# 파일 | 3 | 4 |

EditMode 17개 파일은 방향/점프 수식, 시계가 주입된 상태, 샘플 선택, 매핑과 기하 계산 및 자산 wiring을 다룬다. PlayMode 25개 파일은 자동 Input System/FixedUpdate 루프, 수동 로컬 PhysicsScene, 실제 ContactEvent/CCD 및 Cinemachine Brain을 다룬다. 보조 파일은 수동 완료 주체, 위치만 적용하는 주체, 가상 입력 설정 수명과 새 TestEvidence다. 이들은 테스트 사례를 추가하지 않는다.

게임 시스템의 설계는 [PlayerMotor](PlayerMotor.md), [GroundDetector](GroundDetector.md), [WorldProjection](WorldProjection.md), [DimensionController](DimensionController.md)를 참고한다. 이 문서는 테스트 책임과 유지보수 경계를 설명한다.

## 기존 728개 분류

아래 파일별 기본 분류는 해당 파일의 모든 입력 사례에 적용한다. 카메라 파일의 두 예외는 다음 절에 이름과 대체 경로를 명시했다. 따라서 D를 포함해 728개 모두 분류했으며 미분류 사례는 없다.

| 분류 | 기존 사례 | 결정 |
| --- | ---: | --- |
| A 필수 유지 | 712 | 게임 규칙 또는 고유한 실행/실패 경로 보존 |
| B 통합 가능 | 1 | 카메라 성공 왕복 경로를 기본/회전 시점의 두 독립 사례로 파라미터화 |
| C 제거 검토 | 1 | 별도 카메라 계측 메서드를 없애되 고유 Assert와 회전 조건은 B의 두 번째 사례로 이전 |
| D 보류 | 14 | Bootstrap 자산 구조 검사 2개와 무보정 결함 대조군 12개 유지 |

정리 후 B/C의 기능 검증은 A의 두 사례가 되어 **A 714개, D 14개**다. 기능 검증의 순수 삭제는 없다. D는 미분류나 건너뜀을 뜻하지 않으며 기본 전체 실행에 그대로 포함된다.

### 파일별 검증 책임과 고유 가치

경로는 `Assets/_DimensionTraveler/Tests/` 기준이다. 사례 수는 정리 전후 같으며, 분류는 정리 전 판단이다. `DimensionCameraSceneTests`의 A/B/C는 아래 통합 표를 따른다.

| 모드 | 파일 | 사례 수 | 분류 | 실제 경로와 고유 검증 |
| --- | --- | ---: | --- | --- |
| EditMode | `EditMode/BootstrapSceneTests.cs` | 1 | D | Bootstrap 자산의 정확한 root 이름/구성 및 URP 연결. 구현/씬 구조 결합이 높아 보류 유지 |
| EditMode | `EditMode/CoyoteJumpStateTests.cs` | 18 | A | 유예 시작/소비/복구/만료 및 double 마감 경계. 실제 접지와 점프 자격 분리 |
| EditMode | `EditMode/DimensionCameraMathTests.cs` | 22 | A | 정확한 측면 축/회전 범위 및 독립 속도 재해석 수식. 실제 Brain 경로와 구분 |
| EditMode | `EditMode/DimensionControllerTests.cs` | 37 | A | 실행 주체 stub/주입 시계에서 승인/완료/실패/오래된 ID 및 요청 Gate 소유권 |
| EditMode | `EditMode/DimensionPhysicsRulesTests.cs` | 13 | A | 쌍별 소유권/목표 충돌 예측/override 규칙을 독립적으로 검사 |
| EditMode | `EditMode/DimensionPositionTests.cs` | 25 | A | 목표 계산의 순수 조회/현재 매핑/실제 형상 지지 범위/명시 깊이 및 음성 조건 |
| EditMode | `EditMode/GroundDetectorTests.cs` | 28 | A | 지지 법선/상승 속도/후보와 실제 접지의 구분 및 읽기 전용 상태 계약 |
| EditMode | `EditMode/JumpInputStateTests.cs` | 24 | A | 입력 누름/해제 전달, 타임스탬프, 버퍼 마감과 1회 소비. 실제 Input System 경로와 구분 |
| EditMode | `EditMode/PlayerAirMovementMathTests.cs` | 21 | A | ground/air 오버로드의 상태별 가감속 선택 및 유효하지 않은 rate 경계 |
| EditMode | `EditMode/PlayerJumpMathTests.cs` | 20 | A | 발사/컷 수식, Y만 변경, 잘못된 높이와 중력. 실제 접촉/입력 수명과 구분 |
| EditMode | `EditMode/PlayerMotorMathTests.cs` | 21 | A | 기본 방향/아날로그 크기/속도/가감속 커널. 물리 호출자의 상태 선택과 구분 |
| EditMode | `EditMode/PlayerMotorSceneTests.cs` | 1 | D | Bootstrap의 액션/카메라 참조와 Inspector 기본값. 빠른 wiring 검증이지만 구조 결합이 높아 보류 유지 |
| EditMode | `EditMode/ProjectionContactFilterTests.cs` | 16 | A | 확정된 내부 상단 모서리만 보정하는 숫자 커널과 벽/틈/외곽 음성 조건 |
| EditMode | `EditMode/ProjectionDataTests.cs` | 32 | A | ID/명시 깊이/소유 관계/다중 표현의 메타데이터와 바인딩 수명 |
| EditMode | `EditMode/ProjectionGenerationTests.cs` | 33 | A | 지원 Box 형상과 월드 범위/두께/명시 Refresh/원본 불변/생성 소유권 |
| EditMode | `EditMode/ProjectionGroundingTests.cs` | 14 | A | 투영 SupportSurface의 현재 단일 원본 매핑과 결정성/무효화 |
| EditMode | `EditMode/SupportSurfaceSelectionTests.cs` | 27 | A | 13개 샘플/결정성/동률/15%포인트 히스테리시스의 독립 선택 커널 |
| PlayMode | `PlayMode/BootstrapPhysicsTests.cs` | 1 | A | 저장 Bootstrap에서 실제 중력/바닥 접촉. 순수 수학과 다른 자동 물리 경로 |
| PlayMode | `PlayMode/DimensionBoundaryTransitionDiagnosticsTests.cs` | 34 | A | 저장 씬 A/B B/C, 정지/이동/반대 입력과 실제 E. 대표 변경과 목표 접촉의 단계 증명 |
| PlayMode | `PlayMode/DimensionCameraSceneTests.cs` | 26 | A/B/C | 저장 씬 실제 Brain/입력/데드존/Blend Gate와 독립 이동 기준, 실패/중단/수명 |
| PlayMode | `PlayMode/DimensionControllerIntegrationTests.cs` | 10 | A | 실제 접지/입력과 수동 완료 주체. 물리 커밋 없는 승인 계층 및 Reader 수명 |
| PlayMode | `PlayMode/DimensionPhysicsSceneTests.cs` | 1 | A | 저장 개발 씬의 실제 E/자동 물리/공중 거부/다른 원본 깊이 복귀. 카메라를 끈 독립 물리 wiring 경로 |
| PlayMode | `PlayMode/DimensionPhysicsTransitionTests.cs` | 26 | A | native 목표 접촉 뒤 커밋, mode/filter, 쌍별 무시/완전 이탈/복구 불가와 취소 |
| PlayMode | `PlayMode/DimensionPositionPhysicsTests.cs` | 18 | A | 위치만 실행하는 주체의 native 배치/스냅샷/중첩 보고/제약 및 복구 |
| PlayMode | `PlayMode/DimensionTargetContactTests.cs` | 28 | A | 계획한 sibling 집합과 무관한 접촉 구분, 목표 소실/잘못된 mode/필터/벽/Probe 및 복구 |
| PlayMode | `PlayMode/DimensionVelocityTransitionTests.cs` | 11 | A | 실제 지지 검증 전 속도 미적용, 커밋의 현재 Y/각속도와 실패/취소 복원 |
| PlayMode | `PlayMode/GroundDetectorPhysicsTests.cs` | 25 | A | 실제 Enter/Stay/Exit, Sleep/만료, Compound/Trigger/벽/경사/점프/낙하 |
| PlayMode | `PlayMode/GroundSupportMotorIntegrationTests.cs` | 12 | A | 경계 대표 변경과 점프/착지/버퍼/제거가 상호작용하는 복합 경로 |
| PlayMode | `PlayMode/InputReaderTests.cs` | 3 | A | 가상 Keyboard/Gamepad 액션과 실제 Rigidbody 전달 및 Reader 비활성 수명 |
| PlayMode | `PlayMode/JumpAssistPhysicsTests.cs` | 26 | A | 정확한 수동 물리 간격의 코요테/버퍼 마감과 정상/짧은 점프 높이 |
| PlayMode | `PlayMode/JumpInputIntegrationTests.cs` | 5 | A | 실제 액션 Update에서 자동 Motor FixedUpdate까지 짧은 탭/게임패드/버퍼 전달 |
| PlayMode | `PlayMode/PlayerAirMovementPhysicsTests.cs` | 11 | A | 수동 실제 PhysX에서 지상/공중 전환 단계와 Y 보존 및 감속/반전 |
| PlayMode | `PlayMode/PlayerJumpPhysicsTests.cs` | 9 | A | 자동 물리와 실제 착지의 점프/컷/입력 소비/벽/천장. 버퍼 비활성 대조 포함 |
| PlayMode | `PlayMode/PlayerMotorIntegrationTests.cs` | 4 | A | 이동-반전-버퍼-하단 착지의 조합. 유예 만료 뒤 실제 착지에서만 버퍼 실행 |
| PlayMode | `PlayMode/PlayerMotorPhysicsTests.cs` | 8 | A | 자동 FixedUpdate의 실제 이동/충돌/깊이 잠금/카메라/모드 수명 |
| PlayMode | `PlayMode/ProjectionBoundaryDiagnosticsTests.cs` | 12 | D | 보정을 명시적으로 끈 과거 결함 대조군. 현재 보정 성공 테스트로 대체 단정 불가하여 보류 유지 |
| PlayMode | `PlayMode/ProjectionContactFilterPhysicsTests.cs` | 35 | A | 실제 Discrete/CCD 경계 왕복, 상승/접지/속도, 벽/구멍 및 등록 수명 |
| PlayMode | `PlayMode/ProjectionGenerationPhysicsTests.cs` | 11 | A | 생성 Collider 쿼리와 실제 충돌 활성/분리/자동 prune/Destroy |
| PlayMode | `PlayMode/ProjectionGroundingPhysicsTests.cs` | 20 | A | 투영 위 실제 접촉/이동/점프와 원본 선택 및 모드 분리/버퍼 |
| PlayMode | `PlayMode/SupportSurfacePhysicsTests.cs` | 22 | A | 실제 후보와 독립 witness, 샘플 없는 실제 접촉, 경계 선택 이력 및 제거 |
| PlayMode | `PlayMode/WorldProjectionIntegrationTests.cs` | 11 | A | 6발판 경로/점프, 다중/중첩 원본, 재생성과 10/50/100개 생성 수명/구독 |
| PlayMode | `PlayMode/WorldProjectionPhysicsTests.cs` | 6 | A | 실제 물리와 지연 Destroy에서 원본 데이터/바인딩의 가용성 및 원본 기하 보존 |

전체 원본 목록, 각 사례의 소스 메서드, Setup 메서드, 실제 Assert/호출 경로, 분류 사유와 대체 이름은 로컬 `Logs/Task019/Classification728.json` 및 CSV에 저장했다. 모든 45개 원본 C# 파일을 Editor 조건부 컴파일 기호를 반영한 Roslyn 구문 트리로 읽고 728개 발견 사례와 1:1 연결했다. 이름만 같다는 이유로 중복 판정하지 않았다. 이 로컬 증거는 공유할 때 별도로 보존한다.

## 통합한 두 카메라 검증

| 기존 메서드 | 현재 실행 사례 | 보존/정리 내용 |
| --- | --- | --- |
| `SuccessfulPhysicsBlendsRealPoseThenSettlesToExactSideAxes` | 같은 이름의 `(False)` | 기본 3D 시점에서 실제 물리 성공, 중간 Blend 위치/회전/크기, 정확한 2D 축, 2D 입력과 3D 복귀 유지 |
| `ProjectionTraceSeparatesPhysicsPoseLensAndRendererChanges` | 위 메서드의 `(True)` | yaw를 150px 입력량으로 회전한 조건과 Renderer 표시/원본 지형 위치 불변 Assert를 이전. 기본 조건과 실패 이름을 따로 유지 |

두 메서드는 같은 저장 씬 Setup과 E 왕복/실제 Brain 경로를 공유했다. 이전 계측 테스트의 Orthographic/Perspective 관측과 X=0은 기존 성공 테스트가 해당 단계에서 직접 검사한다. 고유했던 Renderer enabled/active와 원본 지형 위치 불변은 **두 조건 모두**의 왕복 종료에 검사한다.

`CameraUpdatedEvent` 호출 수가 4보다 커야 한다는 Assert는 프레임 수를 게임 규칙으로 만드는 계측 조건이어서 제거했다. 실제 Blend가 진행되고 중간 회전이 존재하는 기능 검증은 유지한다. 모드와 위치를 단순히 마지막에 한 번 확인하는 것으로 축소하지 않았다.

기존 카메라 fixture의 모든 프레임 리스트, 매 프레임 Viewport/행렬/Renderer/Projection 스캔, JSON DTO와 자동 파일 저장을 제거했다. 피사체의 Blend 중 높이 변화와 화면 범위 등 **Assert에 쓰이는 계산은 그대로 남겼다.** 과거 Task 017-A/018의 화면 중심 이탈과 약 131% 크기 변화는 이미 확보한 증거를 보존하고, 필요할 때 별도 계측/직접 플레이로 조사한다. 자동 통과가 모든 시점의 시각적 품질을 보장하지 않는다.

## 유지한 과거 결함 회귀

| 결함/위험 | 유지한 위치와 검증 |
| --- | --- |
| Task 012 내부 경계 상승/접지 상실/속도 변화 | `ProjectionContactFilterPhysicsTests.FullSpeedCrossingAndOldContactExitHaveNoLiftSlowdownOrGroundLoss`: 왕복/Discrete/CCD 실제 접촉, 상승/감속/접지 해제/원본 매핑 검사 |
| 내부 경계와 실제 장애물 구분 | 같은 파일의 `RealStepAndWallMatchUncorrectedPhysics`, `RealGapAndOuterEdgeStillLoseGroundAndFall`, `TouchingCoplanarBoxesRemainContinuousWithoutOverlap` 유지 |
| 경계의 점프/착지 및 등록 수명 | 같은 파일의 `BoundaryJumpAndLandingKeepVariableHeightAndOriginalMapping`과 Clear/제거/외부 생성기/등록 해제/CCD callback 사례 유지 |
| Task 016-A/B의 대표 변경 후 잘못된 롤백 | `DimensionBoundaryTransitionDiagnosticsTests` 34개 전부 유지. A/B 및 B/C, 양방향, 정지/이동/반대 입력과 실제 E 경로 |
| 대표와 독립적인 목표 실제 접촉 | 위 파일의 `afterExecutor` 새 접촉 대기 및 `afterPhysics` 대표 변경/계획 목표 접촉/Accepted 관측 Assert 유지 |
| 목표 접촉 소실 또는 무관한 접촉으로 잘못 성공 | `DimensionTargetContactTests` 28개 전부 유지. 계획 sibling/무관한 동일 Identity/다른 원본/제거/재매핑/잘못된 필터/벽/Probe 음성 조건 |
| 실패/취소/중복/오래된 완료 | `DimensionPhysicsTransitionTests`, `DimensionControllerTests`, `DimensionControllerIntegrationTests`, `DimensionVelocityTransitionTests` 유지 |
| 카메라를 켠 경계와 입력 | `DimensionCameraSceneTests.ActiveCameraAndVelocityPolicyPreserveBothBoundaryTransitions`, Blend Gate/held 입력/Reset/비활성화와 복구 사례 유지 |

파일명에 Diagnostics가 있다는 이유로 경계 34개를 제거하지 않았다. 이 fixture의 일부 프레임 관측은 회귀 Assert 그 자체다. 기본 모드에서도 stage, applied, grounded, 대표 ID, 목표 접촉과 validation을 계속 수집한다. 상세 후보/접촉 캐시/예외 목록과 waitingSteps 같은 Runtime private 필드 조회, 전체 위치 재계산 및 JSON 출력만 선택 진단 모드로 분리했다.

Task 012/012-B와 016-A/B, 017-A/018의 기존 로그 및 수정 전 증거는 삭제하거나 덮어쓰지 않는다. 정리 전 역사 로그의 SHA256 목록을 기록해 실행 후 대조한다.

## 선택 진단 출력과 보조 코드

`PlayMode/TestEvidence.cs`는 텍스트/행/JSON 저장만 담당하는 작은 보조 클래스다. Setup, 물리 시간, 입력이나 Assert를 추상화하지 않는다. 기본 전체 실행은 파일을 쓰지 않는다. 출력이 필요한 경우 **Unity Editor 프로세스**에서 `DIMENSION_TEST_EVIDENCE=1`로 설정한 뒤 관련 사례만 실행한다. CLI를 실행한 셸에만 환경 변수를 설정하면 이미 실행 중인 Editor에는 전달되지 않는다.

```powershell
unity command script eval --code 'Environment.SetEnvironmentVariable("DIMENSION_TEST_EVIDENCE", "1");' --project-path C:\mokapbar\Unity\DimensionTraveler_Remake
unity command test run --mode playmode --filter DimensionBoundaryTransitionDiagnosticsTests --async-tests true --project-path C:\mokapbar\Unity\DimensionTraveler_Remake
# 반환된 실행 ID로 test status를 확인한 뒤 원래 환경 변수 값을 복원한다.
unity command script eval --code 'Environment.SetEnvironmentVariable("DIMENSION_TEST_EVIDENCE", null);' --project-path C:\mokapbar\Unity\DimensionTraveler_Remake
```

새 출력은 `Logs/TestEvidence/<테스트 클래스>/`에만 저장한다. Windows 파일명에서 허용하지 않는 문자는 치환한다. 과거 Task 번호 폴더로 쓰는 테스트는 없다. Player/입력/접지/Projection의 기존 CSV/JSON/TXT 저장 경로도 이 보조 클래스로 모았다.

진단 데이터가 Assert의 입력인 경우에는 선택 모드와 무관하게 수집한다. 예를 들어 가변 점프 높이 표본, 무보정 대조군의 상승/접지 표본, 경계 전환의 필수 단계 관측은 삭제하지 않았다. 반대로 TargetContact의 추가 Capture는 Assert에 사용되지 않으므로 기본 실행에서 생략한다. 공통 Fixture를 새로 만들어 서로 다른 수동 물리/자동 물리/저장 씬 수명을 합치지는 않았다.

## 비용과 실행 전략

정리 전 기준은 Task 018의 실제 전체 실행 **105.76초**다. 아래는 그 실행의 fixture별 결과 duration 합으로, 별도로 실행한 benchmark나 불변 성능 기준이 아니다.

| 고비용 fixture | 사례 | 정리 전 합계 | 유지 이유 |
| --- | ---: | ---: | --- |
| DimensionCameraSceneTests | 26 | 약 45.40초 | 실제 씬/Brain/Blend/입력/수명. 계측은 제거하되 실제 진행 대기는 유지 |
| PlayerJumpPhysicsTests | 9 | 약 17.79초 | 자동 물리의 실제 점프와 착지, 길이/소비 및 벽/천장 |
| JumpInputIntegrationTests | 5 | 약 13.87초 | 실제 액션과 자동 FixedUpdate 사이의 짧은 탭/게임패드/여러 간격 전달 |
| DimensionBoundaryTransitionDiagnosticsTests | 34 | 약 6.64초 | 저장 씬 경계의 원본 선택과 물리 단계별 목표 접촉 |
| WorldProjectionIntegrationTests | 11 | 약 6.25초 | 재생성과 다중/중첩 원본, 생성/정리 및 구독 누적 위험 |

수학 검사와 물리 검사가 같은 6m/s나 Y 보존을 검사해도 경로가 다르다. 전자는 수식/경계값을, 후자는 호출자의 상태 선택과 실제 제약/접촉을 검증한다. 빠른 수동 Simulate 테스트로 실제 액션과 자동 Update/FixedUpdate 테스트를 완전히 대체하지 않았다. 상태 Session stub 검사와 실제 Brain/물리 커밋 검사도 같은 테스트가 아니다.

카메라 Setup의 안정화 대기나 실제 점프/착지 시간을 임의로 줄이지 않았고, timeScale/프로젝트 설정을 바꾸어 실행 시간을 낮추지 않았다. 절감 대상은 불필요한 파일 I/O, 중복된 카메라 계측 구조와 기본 실행의 부가 private 상태 조회다.

## 보류한 부분과 유지보수 결합

- Bootstrap의 정확한 root 이름/컴포넌트와 직렬화 기본값을 검사하는 2개는 자산 구조에 결합돼 있다. 대체 wiring 검증 없이 삭제하지 않는다. 씬 역할이 바뀌면 이 기대값의 책임부터 검토한다.
- `ProjectionBoundaryDiagnosticsTests` 12개는 보정을 명시적으로 끈 원본/투영/연속 표면 대조군이다. 현재 수정된 경계의 성공을 검사하는 fixture와 다르다. 엔진의 무보정 물리 반응에도 의존하므로 업그레이드 때 재검토하되 이번에는 유지했다.
- serialized private 필드를 설정하는 여러 Rig는 Inspector authoring을 재현한다. 검증 목적 없이 임의의 public Runtime setter를 추가하지 않는다. 설정용 reflection과 동작 Assert를 구분한다.
- native 이벤트 구독 수와 매핑 수명을 조회하는 reflection은 실제 누적/유출 위험을 검증한다. 단순히 내부 접근이라는 이유로 삭제하지 않는다. Unity 버전 변경 때 관련 어댑터를 먼저 확인한다.
- 가변 점프와 실제 액션 간격의 내부 반복은 여전히 비용이 있다. 입력 사건/실제 착지/반복 소비라는 고유 위험이 있어 설정 수만 보고 줄이지 않았다. 향후 더 큰 변경이 있을 때 개별 실패 식별과 비용을 함께 검토한다.

## 앞으로의 작성 원칙

1. 모든 신규 기능에 대량의 테스트를 붙이지 않는다. 게임 규칙과 실제 실패 위험을 먼저 적고 최소 사례를 작성한다.
2. 같은 조건을 여러 계층에서 반복하기 전에, 각 계층에서만 잡히는 실패가 있는지 확인한다. 경로/조건/Assert가 모두 같으면 공통 Setup 또는 파라미터화를 검토한다.
3. 실제 버그에는 최소 재현 사례를 추가한다. 수정 전 증거와 수정 후 실패/성공 조건을 연결하고, 증거 수집만 하는 코드는 일반 스위트에서 분리한다.
4. 파라미터화 후에도 입력별 실패를 식별할 수 있어야 한다. 실제 의미가 다른 물리 간격, 입력 장치, 접촉/수명 경로를 같은 성공 값만 보고 삭제하지 않는다.
5. 작은 수정은 해당 파일/fixture 위주로 실행한다. 주요 시스템 완료와 PR 병합 전에는 전체 EditMode/PlayMode 회귀를 실행한다. 문서만 바뀌면 이전 검증의 적용 가능성을 먼저 확인한다.
6. 카메라 연출과 이동 조작감은 실제 플레이를 병행한다. 자동 수치나 테스트 통과를 사람의 체감 품질 승인으로 표현하지 않는다.
7. 사례 수를 성과 지표로 사용하지 않는다. 보호하는 위험, 실패 위치의 명확성, 데이터/Setup 유지비와 실행 비용으로 평가한다.
8. 진단을 추가할 때 과거 증거 경로를 덮어쓰지 않는다. TestEvidence를 선택 실행으로 사용하고 원래 프로세스 환경을 복원한다.
9. 일반 Rig를 묶기 위해 복잡한 테스트 프레임워크를 만들지 않는다. 값싼 작은 중복보다 추상화의 수명/시간/물리 소유권이 복잡해지면 기존 구조를 유지한다.

## Task 019 검증 기록

관련 검증으로 파라미터화 카메라 2개, 기본 출력 모드의 경계 34개, 선택 출력 모드의 무보정 대조군 12개와 계획 sibling 접촉 2개를 실행해 모두 통과했다. 선택 모드에서는 새 경로에 CSV 12개와 JSON 2개가 생성됨을 확인한 뒤 환경 변수를 원래 미설정 상태로 복원했다.

기존 Assert를 구문 트리로 대조해 **427개 Assert 포함 메서드가 동일**함을 확인했다. 변경된 Assert 메서드는 카메라 성공 검증 1개, 제거된 메서드는 카메라 계측 1개이며 위 표대로 고유 조건을 이전했다. 기본 경계 프레임의 필수 Assert와 목표 접촉 음성 조건은 변경하지 않았다. 로컬 `Logs/Task019/AssertionAudit.json`과 `Classification728.json`에 상세 근거가 있다.

### 최종 실행과 시간 비교

| 항목 | Task 018 기준 | Task 019 정리 후 |
| --- | ---: | ---: |
| EditMode | 353 | 353 |
| PlayMode | 375 | 375 |
| 전체 통과 | 728/728 | 728/728 |
| 전체 실행 시간 | 105.76초 | 103.46초 |
| 실패/건너뜀/불확정 | 0/0/0 | 0/0/0 |
| 기존 사례의 대체 매핑 누락 | — | 0 |

정리 후 전체 실행은 **1회**, 실행 ID는 `a33cab10ca7e4122829bcbb55ae92897`이다. 기존 726개 이름을 유지했고 나머지 두 이름은 위 `(False)`/`(True)` 사례로 각각 연결했다. 새로운 입력 사례를 늘리거나 고유 회귀 사례를 잃지 않았다. 2.30초(약 2.17%) 짧았지만 동일 환경에서 반복한 통제 benchmark가 아니므로 전부 정리 효과라고 단정하지 않는다. 확정적으로 제거한 비용은 기본 실행의 카메라 대량 계측, 상세 경계 내부 조회/재계산과 파일 출력이다.

`Logs/Task019/FullResults.json`, `TimingComparison.json`, `FinalAudit.json`에 전체 결과와 fixture별 시간 및 범위 동등성 대조를 보관했다. Task 012의 보정 물리 35개, Task 016-A/B의 경계 34개와 목표 접촉 28개, 합계 **97개 핵심 사례는 이름과 기능 Assert를 보존하고 전부 통과**했다. 다른 관련 회귀도 전체 728개에 포함됐다.

### 변경 파일과 보호 결과

| 파일 | 변경 |
| --- | --- |
| `PlayMode/DimensionCameraSceneTests.cs` | 성공/계측 두 메서드를 기본/회전 두 사례로 통합, 고유 Renderer/지형 불변 Assert 이전, 부가 프레임 수집과 JSON DTO 제거 |
| `PlayMode/DimensionBoundaryTransitionDiagnosticsTests.cs` | 필수 단계 관측은 기본 수집, 상세 reflection/재계산/파일 출력만 선택 실행 |
| `PlayMode/DimensionTargetContactTests.cs` | 파일 출력 전용 Capture를 선택 실행으로 전환 |
| `PlayMode/ProjectionBoundaryDiagnosticsTests.cs` | 무보정 대조군의 역할 주석 수정 및 출력 경로 통합 |
| `PlayMode/ProjectionContactFilterPhysicsTests.cs`, `WorldProjectionIntegrationTests.cs` | 기존 CSV 출력의 선택 실행과 경로 통합 |
| `PlayMode/GroundSupportMotorIntegrationTests.cs`, `ProjectionGroundingPhysicsTests.cs` | TXT 출력의 선택 실행과 경로 통합 |
| `PlayMode/JumpAssistPhysicsTests.cs`, `JumpInputIntegrationTests.cs`, `PlayerJumpPhysicsTests.cs`, `PlayerMotorIntegrationTests.cs` | 높이/입력/통합 결과의 TXT/JSON 출력 통합. Assert용 측정과 실제 진행 대기는 유지 |
| `PlayMode/TestEvidence.cs` 및 Unity 생성 meta | 작은 공통 출력 보조 코드 추가 |
| `Docs/TestSuite.md` | 구조, 전체 분류, 이전 근거, 회귀 보호와 작성 기준 기록 |

기존 테스트 C# 12개를 수정하고 보조 C# 1개와 이 문서를 추가했다. Runtime, 다른 기술 문서, 프로젝트 설정, 개발 씬/프리팹과 패키지는 시작 SHA256과 같다. 기존 테스트 파일을 삭제하지 않았다. 과거 Task 로그 **2,006개도 SHA256이 모두 같아** 수정 전 증거를 보존했다. 선택 출력 확인 때 생성한 새 CSV 12개/JSON 2개는 전체 기본 실행에서 추가/변경되지 않았다.

최종 Unity Console은 **오류 0개, 경고 0개, compilationFailed=false**다. 시작 cursor=20/session=`4b304732d6524b1cb571aaa29b43829c` 이후 기록을 읽었으며 Console을 비우지 않았다. PlayMode 정지, sceneDirty=false, autoTick=false, runInBackground=false로 복원했다. 종료 후 활성 요청/소유 예외/생성 Projection과 프로젝트 native/Brain 이벤트 구독 잔존도 0개다. Git 작업은 수행하지 않았다.

검증 전 파일은 로컬 `Logs/Task019/Before/Tests/`, source/asset 해시는 `BeforeManifest.json`, 역사 로그 해시는 `HistoricalLogsBefore.json`에 있다. 최종 `ConsoleFinalStatus.json`, `ConsoleSinceStart.json`, `FinalResources.json`, `EditorFinal.json` 및 `FinalAudit.json`을 참고한다. 설치된 Unity Pipeline의 `scripts.md`, `build-and-compilation.md`와 `editor-lifecycle-and-observability.md` 기준으로 실행했다. 이 로컬 기록을 공유할 때는 따로 보존해야 한다.

이번 범위의 정리와 전체 회귀 검증은 완료됐다. D 14개 및 위 결합/비용 과제는 근거 없이 제거하지 않고 남겼다. 다음 기능 개발을 진행할 수 있으며, 신규 테스트는 개수보다 고유 실패 위험과 기존 검증의 공백을 기준으로 추가한다.
