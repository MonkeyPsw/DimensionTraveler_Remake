# World Projection — 원본 지형과 투영 데이터

현재 개발 단계는 5-4 World Projection이다. 구현은 Task 010의 원본 식별 및 데이터 구조까지이며, 다음 작업은 Task 011의 2D 투영 Collider 생성이다. 이 문서는 기존 `Task010_WorldProjection.md`의 설계, 제약, 테스트 범위와 실행 이력을 통합했다. 기존 본문의 유효한 내용을 보존한 뒤 중복 경로를 제거했다.

기준은 Unity 6000.7.0f1의 현재 C# 코드와 Bootstrap 직렬화 설정이다. 아래 검증 수치와 Console 결과는 **2026-12-16 Task 010 당시의 저장 기록**이며 이번 문서화에서 재실행하거나 현재 Editor 상태를 다시 검증한 결과가 아니다.

## 목적과 좌표계

World Projection의 목적은 원래 X 깊이가 다른 3D 지형을 2D 이동에서 사용할 별도 충돌 표현과 연결하는 것이다. 확정된 규칙은 다음과 같다.

| 축/평면 | 의미와 규칙 |
| --- | --- |
| 월드 X | 깊이 |
| 월드 Y | 높이 |
| 월드 Z | 횡스크롤 좌우 |
| X=0 | 향후 2D 투영 표현의 기준 평면 |

**원본 3D 지형은 실제 위치와 형상을 보존한다.** 향후 별도 충돌 표현에서 X 깊이 차이를 제거하되 월드 Y/Z 배치를 보존한다. 원본 Transform을 X=0으로 이동시켜 2D를 구현하지 않는다. 현재는 평면 정보와 연결 데이터만 있으며 실제 투영 Collider 생성은 구현하지 않았다.

PlayerMotor의 현재 2D 모드는 월드 Z 이동과 **진입 시 현재 X 고정**이다. X=0 정렬이나 원본 깊이 복원은 수행하지 않는다. 투영 평면 규칙과 현재 Motor의 물리 위치는 아직 자동 연결되지 않는다. 이동과 점프는 [PlayerMotor.md](PlayerMotor.md), 실제 접지는 [GroundDetector.md](GroundDetector.md)에 설명한다.

## 현재 소스와 책임

| 소스 | 실제 역할 |
| --- | --- |
| [SupportSurfaceIdentity.cs](../Assets/_DimensionTraveler/Scripts/Physics/SupportSurfaceIdentity.cs) | 기존 지형 ID 및 Collider 소유 관계와 깊이 조회 |
| [SupportSurface.cs](../Assets/_DimensionTraveler/Scripts/Physics/SupportSurface.cs) | 현재 접촉 Collider의 `SourceIdentity` 조회 |
| [ProjectionSourceData.cs](../Assets/_DimensionTraveler/Scripts/World/ProjectionSourceData.cs) | 원본 Collider 하나의 읽기 전용 데이터와 가용성 |
| [ProjectionMapping.cs](../Assets/_DimensionTraveler/Scripts/World/ProjectionMapping.cs) | 명시적 원본 목록, `ProjectionSourceStatus`, 표현 연결과 조회 |

투영 타입의 네임스페이스는 `DimensionTraveler.World`, Identity와 SupportSurface는 `DimensionTraveler.Grounding`이며 모두 기존 `DimensionTraveler.Runtime`에 있다. `ProjectionMapping`은 일반 C# 객체다. 씬에서 이를 생성/등록하거나 투영 물리를 운영하는 MonoBehaviour는 아직 없다.

## Task 010 변경 이력

| 구분 | 파일 | 역할 |
| --- | --- | --- |
| 수정 | `Assets/_DimensionTraveler/Scripts/Physics/SupportSurfaceIdentity.cs` | 기존 ID 재사용, 원본 객체 및 Collider 소유 관계, 명시적 깊이 기준점 조회 |
| 수정 | `Assets/_DimensionTraveler/Scripts/Physics/SupportSurface.cs` | `SourceIdentity` 읽기 전용 조회 추가 |
| 생성 | `Assets/_DimensionTraveler/Scripts/World/ProjectionSourceData.cs` | Collider 하나에 대한 투영 원본 데이터 |
| 생성 | `Assets/_DimensionTraveler/Scripts/World/ProjectionMapping.cs` | 명시적 원본 목록과 투영 표현의 최소 매핑 |
| 생성 | `Assets/_DimensionTraveler/Tests/EditMode/ProjectionDataTests.cs` | EditMode 32개 조건 |
| 생성 | `Assets/_DimensionTraveler/Tests/PlayMode/WorldProjectionPhysicsTests.cs` | PlayMode 6개 조건 |
| 생성 | 위 신규 C# 파일 4개의 `.meta` | Unity 에셋 GUID |
| 당시 생성 | `Docs/Task010_WorldProjection.md` | 설계 규약과 검증 보고서. 현재 문서로 통합 |

Task 010에서는 씬, 프리팹, 패키지와 어셈블리 구성을 변경하지 않았다. `Logs/Task010/`은 기존 Git 제외 경로이며 실행 결과와 시작 시점 해시를 보관한다. 이 문서화 작업의 변경 대상은 Docs 안의 Markdown뿐이다.

## Task 008 ID 분석과 재사용

`SupportSurfaceIdentity.surfaceId`는 Inspector에서 작성해 직렬화하는 문자열이다. 공백을 Trim한 `SurfaceId`를 Ordinal 기준으로 비교한다. 기존 구현에는 GUID 자동 발급이나 전역 중복 검사 기능이 없다.

논리 ID는 Collider별이 아니라 **동일 GameObject의 지형별**이다. 그 객체에 있는 여러 Collider는 같은 ID를 사용한다. 부모의 Identity를 자식 Collider가 상속하지 않는다. 각 물리 형상은 `GetColliderKey`의 씬 경로, 계층 이름/순서 및 Collider 컴포넌트 순서로 구별한다.

접지에서는 명시 ID가 없어도 `hierarchy:` 키를 사용한다. 중복된 명시 ID가 있어도 물리 Collider 키로 동률을 해결한다. 이 키는 계층 편집에 따라 달라질 수 있으므로 투영 원본의 지속 ID로 사용하지 않는다. `GetInstanceID()`도 지속 ID로 사용하지 않는다.

따라서 별도 `WorldGeometryIdentity` 컴포넌트를 만들지 않고 `SupportSurfaceIdentity`를 확장했다. 지속 식별자는 기존 `SurfaceId`, 런타임 소유 관계는 Identity, GameObject 및 Collider 참조로 나눈다. 다른 실행 세션에서 Unity 객체 참조를 저장 ID처럼 재사용할 수 없다.

현재 Bootstrap의 명시 ID는 `prototype.floor`, `prototype.support-a`, `prototype.support-b`다. 씬을 다시 저장하거나 깊이 설정을 추가하지 않았으므로 기존 발판은 접지에 계속 쓰이며, 명시적 깊이를 설정하기 전에는 투영 원본으로 유효하지 않다.

## 원본 지형과 깊이 규약

### Inspector 기본값과 Bootstrap 설정

| 직렬화 필드 | C# 기본값 | 현재 Bootstrap |
| --- | --- | --- |
| `surfaceId` | null(`SurfaceId` 조회는 빈 문자열) | `prototype.floor`, `prototype.support-a`, `prototype.support-b` |
| `hasProjectionDepth` | false | 필드 미직렬화, 기본 false |
| `projectionDepthLocalPoint` | Vector3.zero | 필드 미직렬화, 기본 (0,0,0) |

`SupportSurfaceIdentity`는 DisallowMultipleComponent이며 같은 객체의 Collider를 요구한다. 명시 깊이를 설정하지 않은 현재 씬은 접지에 사용할 수 있지만 ProjectionMapping의 Valid 원본은 아니다. 직렬화 값을 맞추기 위해 이번 문서화에서 씬을 저장하거나 필드를 추가하지 않았다.

### 소유 관계와 깊이 조회

`SourceObject`는 Identity가 붙은 GameObject, `GetSourceColliders()`는 같은 GameObject의 현재 Collider 배열이다. 조회할 때 읽으므로 추가되거나 제거된 Collider 목록을 캐시하지 않는다. 호출자가 반환 배열을 바꾸어도 실제 컴포넌트나 매핑 원본 목록은 바뀌지 않는다.

Inspector의 `Has Projection Depth`를 켜고 `Projection Depth Local Point`를 작성한다.

```csharp
sourceDepth = identity.transform.TransformPoint(projectionDepthLocalPoint).x;
```

이 점은 플레이어가 지지할 의도된 깊이의 기준점이다. 월드 X가 깊이이고, Y가 높이, Z가 횡스크롤 좌우다. 기준점은 원본 Transform의 회전과 스케일을 반영한다. 예를 들어 위치 X=5, Yaw=90도, Scale Z=4, 로컬 기준점 Z=2이면 원본 깊이는 X=13이다.

Collider 중심이나 AABB 중심을 깊이로 추정하지 않는다. Collider 중심과 기준점이 달라도 기준점의 X를 사용한다. 명시적 설정이 없거나 변환된 점에 NaN/Infinity가 있으면 깊이 조회는 실패한다. `Try` 메서드가 실패할 때 반환한 0을 유효한 깊이로 해석하면 안 된다.

Identity의 `TryGetSourceDepth` 자체는 깊이 설정만 검사한다. ID 존재 및 Collider 존재는 `IsProjectionSourceValid`, 개별 소유 관계는 `ProjectionSourceData.TryCreate`, 목록 범위의 ID 유일성은 ProjectionMapping에서 추가로 확인한다.

하나의 Identity는 하나의 기준 깊이를 가진다. 같은 객체의 Collider마다 다른 깊이를 자동 계산하지 않는다. 서로 독립적인 깊이가 필요한 발판은 고유 ID를 가진 별도 원본으로 작성한다. 회전한 지형도 지정한 점의 깊이까지만 지원하며, 복잡한 지지면 전체의 최적 깊이를 계산한 것은 아니다.

## ProjectionSourceData

읽기 전용 구조체로 다음 정보를 제공한다.

| 속성 | 의미 |
| --- | --- |
| `SourceId` | 생성 시점의 지속 원본 ID |
| `Identity` | 기존 SupportSurfaceIdentity 참조 |
| `SourceObject` | 원본 지형 GameObject 조회 |
| `SourceCollider` | 원본의 개별 물리 형상 참조 |
| `SourceDepth` | 생성 시점의 명시 기준점 월드 X |
| `ProjectionPlane` | 법선 +X, 원점을 지나는 월드 X=0 평면 |
| `IsValid` | Identity/Collider가 존재하고 소유 관계, ID 및 깊이가 스냅샷과 일치하는지 |
| `IsAvailable` | IsValid이며 Collider가 enabled, activeInHierarchy이고 Trigger가 아닌지 |

`TryCreate`는 원본 메타데이터와 소유 관계를 확인한다. 전체 원본 사이의 ID 유일성은 알 수 없으므로 월드 후보 수집에는 `ProjectionMapping.TryGetSourceData`를 사용한다.

ID 또는 X 깊이가 변경되거나 원본 Identity/Collider가 파괴되면 예전 데이터의 `IsValid`가 false가 된다. 새 원본 데이터는 다시 조회해야 한다. 다른 원본의 ID가 뒤늦게 중복되는 경우까지 개별 데이터가 전역 감시하지는 않으며, 매핑 조회가 그 중복을 다시 확인한다.

Collider 비활성화, GameObject 또는 부모 비활성화, Trigger 변경은 구조적 데이터를 제거하지 않는다. `IsValid`는 유지되고 `IsAvailable`이 false가 된다. Identity 컴포넌트의 enabled는 물리 활성 여부를 뜻하지 않으므로 그것만 꺼도 Collider가 활성 상태라면 `IsAvailable`은 true다. 물리 엔진의 모든 충돌 가능 조건이나 실제 지지 접촉을 판정하는 속성은 아니다.

평면 정보는 데이터일 뿐이다. 실제 형상이나 Transform을 투영하지 않는다. 향후 투영 시 X 차이를 제거하고 월드 Y/Z를 보존할 기준이다.

## ProjectionMapping과 실패 정책

`new ProjectionMapping(sourceIdentities)`에 대상 월드의 원본 목록을 명시적으로 전달한다. 비활성 원본도 포함해야 한다. 생성자는 목록을 복사하고 같은 Identity 참조의 반복만 제거한다. 전역 검색, 자동 등록, 수명 주기 이벤트나 대규모 캐시는 추가하지 않았다.

| 조회 | API 및 규약 |
| --- | --- |
| 원본 ID → Identity | `GetSourceStatus(id, out identity)` |
| 원본 ID → 깊이 | `TryGetSourceDepth(id, out depth)` |
| 원본 ID → Collider 목록 | `TryGetSourceColliders(id, out colliders)` |
| 원본 Collider → 원본 데이터 | `TryGetSourceData(collider, out data)` |
| 투영 표현 → 여러 원본 Collider 데이터 | `TryGetProjectionSources(representation, out data)` |
| 기존 표현과 원본 연결/해제 | `TryBindProjection` / `UnbindProjection` |

지형 참조에서 Collider 목록으로 갈 때는 Identity의 `GetSourceColliders()`를 사용한다. 매핑 등록 여부와 ID 유일성까지 확인하려면 해당 `SurfaceId`로 매핑 조회를 사용한다.

`GetSourceStatus`는 다음 결과를 반환한다. 실패 시 `out identity`는 null이고, 다른 Try 조회도 빈 결과 또는 기본값을 반환한다.

- `MissingId`: 요청 ID가 null/빈 문자열/공백
- `NotFound`: 해당 원본이 목록에 없거나 파괴됨
- `DuplicateId`: 서로 다른 살아 있는 Identity가 동일 ID를 선언함
- `InvalidSource`: ID는 하나지만 명시 깊이 또는 원본 Collider가 없음
- `Valid`: 구조적으로 유효한 단일 원본

중복된 원본이 비활성 상태이거나 깊이 설정이 누락되어도 `DuplicateId`를 반환한다. 후보 수집 순서로 임의의 원본 깊이를 선택하지 않는다. 원본 ID나 메타데이터를 수정하면 다음 조회에 반영된다. 프리팹 복제 및 런타임 Instantiate는 직렬화 ID도 복사하므로, 복제 인스턴스마다 고유한 명시 ID를 부여해야 한다. 이 단계에서는 ID를 자동 발급하거나 충돌을 자동 수정하지 않는다.

원본 객체 집합이 늘어나거나 씬이 다시 로드되면 매핑을 새 목록으로 재구성한다. 현재 목록에 포함되지 않은 다른 월드의 중복을 검사하지 않는다. 씬 전체 유일성이 필요하면 호출자가 씬의 모든 대상 원본을 전달해야 한다.

### 투영 표현 연결

이번 단계에서는 실제 투영 Collider가 없다. 테스트는 기존 Collider 참조를 연결 토큰으로만 전달하며, PlayMode의 토큰은 비활성 Collider다. 런타임 코드에서 Collider 생성, Transform 이동, 레이어 변경이나 물리 설정 변경은 하지 않는다.

`TryBindProjection`은 비어 있지 않은 원본 Collider 목록 전체를 검증한 뒤 연결을 교체한다. 잘못된 연결 교체 요청은 기존 연결을 보존한다. 동일 Collider의 반복은 제거하고, 원본 ID와 기존 ColliderKey 순으로 정렬한다. 원본 Identity를 가진 Collider를 투영 표현으로 등록하지 않는다.

하나의 표현은 여러 원본 ID 및 각 원본의 여러 Collider를 참조할 수 있다. 반환값은 Collider별 데이터 목록이며 동일 원본 ID가 반복될 수 있다. 서로 다른 깊이 후보 중 하나를 고르는 규칙은 구현하지 않았다.

연결은 ID/깊이/소유 관계의 스냅샷을 보관한다. 이후 조회는 연결된 모든 원본의 유효성과 월드 범위 ID 유일성을 재확인한다. 하나라도 잘못되면 전체 조회가 실패하며 부분 결과나 다른 원본으로의 자동 대체를 반환하지 않는다. ID나 깊이를 변경한 뒤에는 명시적으로 재연결해야 한다. 비활성 원본 데이터는 조회할 수 있으므로 사용 직전에 각 `IsAvailable`도 확인한다.

매핑은 생성 주체가 관리하는 작은 일반 C# 객체다. 표현을 제거할 때 `UnbindProjection`을 호출하거나 매핑 전체를 폐기한다. 파괴된 표현 참조도 명시적으로 해제할 수 있다. 자동 정리 서비스는 만들지 않았다.

## SupportSurface 호환성

`SupportSurface.SourceIdentity`는 기존 Collider에서 동일 객체의 Identity를 읽는다. 기존 `Id`, `ColliderKey`, `HasExplicitId`, 접촉 스냅샷, 지지율 및 `DepthDistance` 계산은 그대로다. `SourceIdentity` 자체는 현재 메타데이터 조회이므로 과거 스냅샷의 ID와 달라질 수 있다.

접지 선택에서 사용하는 `DepthDistance`는 여전히 Collider bounds 중심과 플레이어 사이의 X 거리다. 새 투영 기준 깊이로 교체하지 않았다. 지지율 우선순위, 동률 정렬, 15%포인트 히스테리시스, GroundDetector 접지 기준 및 PlayerMotor는 변경하지 않았다.

투영용 ID/깊이가 없어도 기존 접지는 계속 동작한다. 반대로 구조적으로 유효한 투영 데이터가 실제 현재 지지 발판임을 뜻하지는 않는다.

### GroundDetector와 아직 연결되지 않은 경로

현재 접지에서 제공하는 조회 경로는 실제 원본 Collider의 접촉 → `SupportSurfaceIdentity.Describe` → `SupportSurface.SourceIdentity`까지다. ProjectionMapping 조회는 외부 호출자가 별도로 연결해 사용할 API이며 GroundDetector와 PlayerMotor 자체는 이를 호출하지 않는다. Probe, 13개 샘플, 발판 선택, 코요테 및 점프 버퍼는 원본 깊이를 이용해 동작하지 않는다.

투영 표현은 원본 Identity가 없는 별도 Collider 참조로 등록하며 `TryBindProjection`은 표현에 SupportSurfaceIdentity가 있으면 거부한다. 반면 현재 SupportSurface의 SourceIdentity는 접촉 Collider와 같은 객체의 Identity만 찾는다. 따라서 **향후 투영 Collider 접촉에서 원본을 자동으로 찾는 연결은 아직 구현되지 않았다.** Task 011 이후 담당 주체가 매핑을 통해 원본 후보를 얻는 경로를 별도로 연결해야 한다.

새로운 접촉 조회 경로에서도 실제 접지가 없으면 현재 SupportSurface를 남기지 않는 규칙을 유지해야 한다. 매핑의 구조적 IsValid, 현재 물리 가용성 IsAvailable과 실제 GroundState.IsGrounded는 서로 다른 사실이다.

## Task 010 당시 검증 결과와 현재 문서 확인

이번 작업은 소스/설정/테스트 코드 및 아래 저장 결과를 읽어 문서와 대조했으며 테스트를 재실행하지 않았다. 당시 결과는 현 상태의 새로운 회귀 검증을 의미하지 않는다. 로컬 Logs 파일은 Git 제외 경로이므로 다른 체크아웃에서는 존재하지 않을 수 있다.

변경 전 전체 테스트: **287/287 통과**, 실패/건너뜀/불확정 0개.

신규 테스트 최종 단독 실행: **38/38 통과**. EditMode 32개, PlayMode 6개.

최종 전체 실행: **325/325 통과**, 실패/건너뜀/불확정 0개. 변경 전 287개의 테스트 이름을 최종 결과와 대조해 누락 0개, 회귀 실패 0개를 확인했다.

| 구분 | 기존 | 신규 | 최종 통과 |
| --- | ---: | ---: | ---: |
| EditMode | 161 | 32 | 193 |
| PlayMode | 126 | 6 | 132 |
| 전체 | 287 | 38 | 325 |

최종 전체 실행 ID: `9095e09cdedb44a5baaa3b0f9685565d`. 최종 신규 단독 실행 ID: `b7a91e7e13534be9b0b7e711aeea3989`.

Task 010 종료 시 Unity Console: **오류 0개, 경고 0개**, `compilationFailed=false`, 컴파일 진행 없음. 당시 Pipeline 기록 버퍼에는 수정 전 컴파일 오류 1건이 남아 있었으며 당시 Console의 오류 수와 구분한다. Console을 수동으로 비우지 않았다. 당시 Editor는 PlayMode 정지, 씬 dirty=false, Run In Background=false였으며 테스트를 위해 임시 활성화한 auto tick도 시작 상태인 false로 복원했다. 이번 문서화에서 현재 Console이나 Editor 상태를 새로 확인한 것은 아니다.

Task 010 작업 시작 시점 추적 파일 172개의 SHA256을 대조했다. 당시 기존 파일 중 변경된 것은 위 표의 SupportSurface 및 SupportSurfaceIdentity 2개뿐이다. 기존 테스트, 씬, PlayerMotor, GroundDetector, SupportSurfaceSelector와 패키지/어셈블리 파일은 당시 시작 시점 바이트를 유지했다. Unity가 테스트 중 자동 갱신한 `Assets/Settings/Mobile_RPAsset.asset`은 시작 해시와 일치하는 바이트로 복원했다. 당시 `git diff --check`도 통과했다.

로컬 실행 증거는 `Logs/Task010/BaselineResults.json`, `FocusedFinalResults.json`, `FullFinalResults.json`, `RegressionComparison.json`, `CompileResult.json`, `ConsoleFinal.json`, `ConsoleSinceStart.json`, `EditorFinal.json`, `FinalChangeAudit.json`에 보관한다.

EditMode는 ID의 직렬화 왕복, 수집 순서와 계층 변경, 동일 Y/Z의 다른 X, 복수 Collider와 자식 비소유, 회전/스케일 및 중심과 다른 기준점, ID 누락/중복/복제, NaN/Infinity, 파괴/미등록 참조, 활성 상태, 다중 원본 표현, 원자적 재연결 및 오래된 연결 거부를 검증한다.

PlayMode는 독립 3D PhysicsScene의 실제 GameObject/Collider를 사용한다. 비활성화/재활성화, 프레임을 기다린 실제 Destroy, 다중 Collider, 다른 X 깊이, 원본 Transform/Collider/레이어 및 Collider 수 보존을 검증한다. 두 이동 모드에서 실제 착지, 6m/s Motor 목표 속도, 점프 초기 속도, 점프 중 지지 해제와 재착지를 검사하며 원본 깊이가 3이어도 플레이어 X=0을 유지한다.

신규 테스트 작성 중 형식이 다른 Collider 배열의 암시적 형식 선언으로 컴파일 오류 1건을 수정했다. 첫 실행의 이동 검사 2건은 마찰 적용 후 속도를 Motor 목표값과 비교해 실패했다. 검사를 Motor 계산 직후로 옮겨 6m/s 기대값을 유지했고 이후 신규 38개가 통과했다. 기존 테스트의 기대값을 변경하지 않았다.

## 직접 확인 방법

1. Unity에서 `Window > General > Test Runner`를 연다.
2. EditMode에서 `ProjectionDataTests`를 실행한다. 32개가 통과해야 한다.
3. PlayMode에서 `WorldProjectionPhysicsTests`를 실행한다. 6개가 통과해야 한다.
4. 각 탭의 전체 테스트를 실행해 기존 테스트까지 확인한다.
5. Inspector에서 시험할 발판의 `SupportSurfaceIdentity`에 고유 `Surface Id`를 입력하고 `Has Projection Depth` 및 `Projection Depth Local Point`를 설정한다. 이 설정은 수동 확인용이며 이번 변경에는 저장된 씬 변경이 없다.

기존 Bootstrap 씬의 오브젝트는 추가하지 않았다. 테스트 오브젝트는 자동화 fixture가 독립 씬에서 생성하고 종료 시 제거한다. 위치/크기 보존 테스트는 회전한 발판에 여러 원본 Collider를 사용한다. 별도 화면이나 디버그 오버레이는 없다.

CLI 재현 예시(프로젝트가 열려 있고 PlayMode가 정지된 상태):

```powershell
unity command test run --project-path 'C:\mokapbar\Unity\DimensionTraveler_Remake' --caller plugin --skill unity-pipeline --mode all --filter Projection --async-tests true
unity command test status --project-path 'C:\mokapbar\Unity\DimensionTraveler_Remake' --caller plugin --skill unity-pipeline --id '<반환된 실행 ID>' --detail failures
```

전체 회귀 실행은 `--filter Projection`을 생략한다. 실행 요청 성공만으로 테스트 통과로 판단하지 않고 완료 상태와 summary를 확인한다.

## 지원 한계와 Task 011 연결

- 원본마다 명시적 깊이 하나를 지원한다. 비정형 지지면 최적 깊이, 깊이가 변하는 이동 지형과 Collider별 지지점은 추가 설계 및 검증 대상이다.
- 동일 GameObject의 복수 Collider를 지원한다. 복잡한 부모/자식 지형 소유 계층은 지원하지 않는다.
- ID 작성과 복제 인스턴스 구분은 호출자/레벨 작성자의 책임이다. 자동 GUID 발급, 중복 자동 교정, 저장 파일 마이그레이션은 없다.
- 원본 목록 범위를 호출자가 제공한다. 원본 생성/파괴 및 씬 로드 수명 주기를 관리할 주체는 추후 연결해야 한다.
- Task 011에서는 원본 데이터로부터 별도 투영 Collider를 만드는 주체가 검증된 전체 원본 목록, 표현 연결/해제 및 가용성 확인을 담당해야 한다. 여러 원본이 겹칠 때의 후보 선택과 재연결 조건도 별도 검증이 필요하다.
- 실제 투영 형상 생성, 차원 전환, 레이어 전환, 플레이어 깊이 정렬, Collision Manager 및 Physics Coordinator는 구현하지 않았다.

### Task 011 착수 시 확인할 항목

다음은 향후 구현/검증할 항목이며 현재 완료 기능이 아니다.

1. 지원할 원본 Collider 형식과 회전/스케일의 투영 형상 규칙을 정하고, 원본과 분리된 X=0 표현을 생성한다. Unity 3D Rigidbody/Collider 기반 프로젝트이며 이 문서는 Collider2D 도입을 결정하지 않는다.
2. 월드 Y/Z 배치 및 원본 Transform/Collider 보존을 검사한다. 기본 씬 발판에는 명시적 깊이가 아직 없으므로 기준점 작성/등록 범위를 먼저 정한다.
3. 전체 원본 범위의 고유 ID, 다중 Collider 및 비활성 원본을 전달하고 표현 생성 후 `TryBindProjection`에 연결한다. 표현 제거 시 Unbind 또는 매핑 수명 종료를 수행한다.
4. 생성된 표현은 현재 SourceIdentity 직접 조회와 자동 호환되지 않는다. 접촉에서 매핑 원본 후보를 읽는 담당 주체, 다중 원본 선택 규약과 기존 히스테리시스 보존 조건을 설계한다.
5. 원본 ID/깊이 변화 시 스냅샷 무효화와 명시 재연결, 원본/표현 비활성화/파괴, 씬 재로드와 원본 집합 변경 시 재구성을 검증한다. 현재 데이터 구조가 Y/Z 전체 형상 변경까지 감시하는 것은 아니다.
6. 투영 형상 테스트와 기존 회귀 테스트를 실행한다. Task 010의 38개 데이터 검사가 생성된 형상의 충돌 정확도를 증명하지는 않는다.

차원 전환, 충돌 레이어 전환, 플레이어 깊이 정렬, Coordinator의 구현 범위와 실행 순서는 이후 작업에서 별도로 확정해야 한다. 여기서 미래 설계의 구현 완료를 주장하지 않는다.

### 문서 통합 확인

기존 Task 010 문서의 파일 이력, ID 분석, 깊이 규약, SourceData/Mapping API, 실패 및 수명 정책, SupportSurface 호환성, 테스트 수치/실행 ID/실패 수정 이력, Console 기록, 해시 감사, 재현 절차와 지원 한계를 모두 현재 문서에 유지했다. 반복 내용을 보관하는 별도 Task010 Markdown은 남기지 않는다.

이번 문서화에서는 클래스/메서드 이름, C# 초기값 및 Bootstrap 직렬화 값과 테스트 fixture/저장 결과를 대조했다. 세 문서의 상대 링크와 코드 블록, 공백 및 `git diff --check`를 확인했고 문서 밖 180개 파일은 문서화 시작 시점과 SHA256이 같다. 작업 시작 전부터 남아 있던 Task 010의 코드/테스트 변경을 유지했으며 이번 추가 변경은 Docs 안의 세 문서 생성 및 이전 문서 통합에 한정된다. 이번 작업에서 새로운 런타임 실패를 재현하거나 현재 테스트/Console 결과를 검증한 것은 아니다.

원본 프로젝트 `G:\KDT_Unity\DimensionTraveler`는 수정하지 않았다. Git은 상태/기록/차이 읽기에만 사용하며 브랜치, 커밋, Push, Pull, 병합과 기록은 변경하지 않는다. Task 010 당시 작업 시작 커밋과 추적 파일 SHA256은 `Logs/Task010/`에 보관한다.

Unity 작업에는 `using-unity`의 `unity-cli.md`, `build-run-test.md`, `integration-advanced.md`, `unity-pipeline.md` 및 설치된 Pipeline의 `commands/build-and-compilation.md`, `commands/editor-lifecycle-and-observability.md`, `commands/runtime.md`, `connectivity.md` 지침을 참고했다.
