# World Projection — 원본 지형과 투영 데이터

Task 016은 기존 플레이어별 필터를 ProjectionPlayerCollisionMode로 재사용해 실제 물리 차원 전환을 연결했다. Runtime 플레이어별 충돌 사용권을 보유하므로 한 플레이어의 3D 복귀가 다른 2D 플레이어의 표현을 끄지 않는다. 따라서 생성기의 CollisionsEnabled만으로 현재 게임 차원을 판단하지 않는다. 실제 전환 플레이어는 실측한 우선순위 63을 사용하고 기존 개발용/생성 표현의 64는 유지한다. [DimensionController.md의 Task 016 절](DimensionController.md#task-016--실제-물리-차원-전환-및-중첩-예외)에 원자성, 중첩 예외와 엔진 경계값 계측을 설명했다. 아래는 기존 Task의 설계/검증 이력이다.

현재 개발 단계는 5-4 World Projection이다. Task 010의 식별/데이터, Task 011의 별도 BoxCollider 생성에 Task 012의 GroundDetector 투영 접촉과 개발용 플레이 환경을 연결했고, Task 012-B에서 내부 경계 접촉 보정을 추가했다. Task 013에서는 현재 지원 범위의 통합 검증을 완료했다. 다음은 5-5 Dimension Controller이며, 연동 전 결정할 정책은 마지막 절에 정리한다. 기존 설계와 실행 이력은 유지한다.

기준은 Unity 6000.7.0f1의 현재 C# 코드와 씬 설정이다. Task 010~011 검증 절의 수치/Console은 당시 기록이며, Task 012에서 실제 실행한 결과는 뒤의 별도 절에 기록한다.

## 목적과 좌표계

World Projection의 목적은 원래 X 깊이가 다른 3D 지형을 2D 이동에서 사용할 별도 충돌 표현과 연결하는 것이다. 확정된 규칙은 다음과 같다.

| 축/평면 | 의미와 규칙 |
| --- | --- |
| 월드 X | 깊이 |
| 월드 Y | 높이 |
| 월드 Z | 횡스크롤 좌우 |
| X=0 | 2D 투영 Collider의 기준 평면 |

**원본 3D 지형은 실제 위치와 형상을 보존한다.** 별도 충돌 표현에서 X 깊이 차이를 제거하되 월드 Y/Z 배치를 보존한다. 원본 Transform을 X=0으로 이동시켜 2D를 구현하지 않는다. Task 010은 평면 정보와 연결 데이터까지 구현했고, Task 011은 지원 범위를 제한해 별도의 Unity 3D BoxCollider를 생성한다.

PlayerMotor의 현재 2D 모드는 월드 Z 이동과 **진입 시 현재 X 고정**이다. X=0 정렬이나 원본 깊이 복원은 수행하지 않는다. 투영 평면 규칙과 현재 Motor의 물리 위치는 아직 자동 연결되지 않는다. 이동과 점프는 [PlayerMotor.md](PlayerMotor.md), 실제 접지는 [GroundDetector.md](GroundDetector.md)에 설명한다.

## 현재 소스와 책임

| 소스 | 실제 역할 |
| --- | --- |
| [SupportSurfaceIdentity.cs](../Assets/_DimensionTraveler/Scripts/Physics/SupportSurfaceIdentity.cs) | 기존 지형 ID 및 Collider 소유 관계와 깊이 조회 |
| [SupportSurface.cs](../Assets/_DimensionTraveler/Scripts/Physics/SupportSurface.cs) | 현재 접촉 Collider의 `SourceIdentity` 조회 |
| [ProjectionSourceData.cs](../Assets/_DimensionTraveler/Scripts/World/ProjectionSourceData.cs) | 원본 Collider 하나의 읽기 전용 데이터와 가용성 |
| [ProjectionMapping.cs](../Assets/_DimensionTraveler/Scripts/World/ProjectionMapping.cs) | 명시적 원본 목록, `ProjectionSourceStatus`, 표현 연결과 조회 |
| [BoxProjectionGeometry.cs](../Assets/_DimensionTraveler/Scripts/World/BoxProjectionGeometry.cs) | 지원 형상 검사, 월드 범위 및 X 두께 검증 |
| [WorldProjectionGenerator.cs](../Assets/_DimensionTraveler/Scripts/World/WorldProjectionGenerator.cs) | 명시적 생성/갱신, 등록 표현의 수명/충돌 정책, Gizmos |
| [ProjectionColliderLink.cs](../Assets/_DimensionTraveler/Scripts/World/ProjectionColliderLink.cs) | 접촉 표현에서 소유 생성기의 현재 매핑으로 가는 연결 및 소유 객체 참조 |
| [ProjectionPlayground.cs](../Assets/_DimensionTraveler/Scripts/Debug/ProjectionPlayground.cs) | 개발용 플레이어 Collider 필터, 접지 모드 설정/복원 및 상태 Gizmos |

투영 타입의 네임스페이스는 `DimensionTraveler.World`, Identity와 SupportSurface는 `DimensionTraveler.Grounding`이며 모두 기존 `DimensionTraveler.Runtime`에 있다. `ProjectionMapping`은 일반 C# 객체이고 생성기가 표현의 수명을 관리한다. Bootstrap은 변경하지 않았고 별도 개발 씬에 플레이 환경을 구성했다. 실제 차원 전환 시스템은 없다.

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

ProjectionSourceData 자체는 평면 정보를 제공할 뿐 실제 형상이나 Transform을 변경하지 않는다. Task 011의 별도 생성 주체가 이 원본 데이터 및 기준 평면을 사용한다.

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

Task 010 당시에는 실제 투영 Collider가 없었다. 해당 데이터 테스트는 기존 Collider 참조를 연결 토큰으로만 전달하며 PlayMode의 토큰은 비활성 Collider다. Task 011에서는 생성된 실제 BoxCollider를 같은 매핑 API에 등록한다. 원본의 위치와 물리 설정은 변경하지 않는다.

`TryBindProjection`은 비어 있지 않은 원본 Collider 목록 전체를 검증한 뒤 연결을 교체한다. 잘못된 연결 교체 요청은 기존 연결을 보존한다. 동일 Collider의 반복은 제거하고, 원본 ID와 기존 ColliderKey 순으로 정렬한다. 원본 Identity를 가진 Collider를 투영 표현으로 등록하지 않는다.

하나의 표현은 여러 원본 ID 및 각 원본의 여러 Collider를 참조할 수 있다. 반환값은 Collider별 데이터 목록이며 동일 원본 ID가 반복될 수 있다. 서로 다른 깊이 후보 중 하나를 고르는 규칙은 구현하지 않았다.

연결은 ID/깊이/소유 관계의 스냅샷을 보관한다. 이후 조회는 연결된 모든 원본의 유효성과 월드 범위 ID 유일성을 재확인한다. 하나라도 잘못되면 전체 조회가 실패하며 부분 결과나 다른 원본으로의 자동 대체를 반환하지 않는다. ID나 깊이를 변경한 뒤에는 명시적으로 재연결해야 한다. 비활성 원본 데이터는 조회할 수 있으므로 사용 직전에 각 `IsAvailable`도 확인한다.

매핑은 생성 주체가 관리하는 작은 일반 C# 객체다. 표현을 제거할 때 `UnbindProjection`을 호출하거나 매핑 전체를 폐기한다. 파괴된 표현 참조도 명시적으로 해제할 수 있다. 자동 정리 서비스는 만들지 않았다.

## SupportSurface 호환성

일반 원본 접촉의 SourceIdentity는 같은 객체의 Identity를 읽는 기존 규약이다. Task 012의 투영 접촉은 매핑된 원본 Identity/Collider와 기준 깊이를 읽는다. 실제 접촉 Collider와 원본 Collider를 분리해 제공하며 Id와 원본 키는 기존 식별 체계를 따른다.

접지 선택의 DepthDistance는 원본 Collider bounds 중심과 플레이어 사이의 X 거리다. 일반 원본은 접촉 Collider 자체, 투영 접촉은 매핑 원본 Collider를 사용한다. 새 기준점 깊이를 순위에 도입하지 않았다. 지지율 우선순위, 동률 정렬, 15%포인트 히스테리시스, 법선/상승 속도 접지 기준과 PlayerMotor는 유지했다.

투영용 ID/깊이가 없어도 기존 접지는 계속 동작한다. 반대로 구조적으로 유효한 투영 데이터가 실제 현재 지지 발판임을 뜻하지는 않는다.

### GroundDetector와 연결된 경로

일반 원본 접촉은 기존 Describe 경로를 사용한다. 투영 접촉은 ProjectionColliderLink를 통해 현재 ProjectionMapping에서 원본을 확인한 뒤 기존 샘플/선택기에 전달한다. PlayerMotor는 여전히 원본 깊이로 플레이어를 이동시키지 않으며 코요테와 버퍼 상태도 실제 접지와 분리한다.

투영 표현에는 원본 Identity를 복제하지 않는다. TryBindProjection의 Identity 거부 규칙도 유지한다. 별도 Link는 ID를 발급/저장하는 중복 식별 구조가 아니라 생성기와 현재 매핑을 조회하는 경로다. Task 012는 단일 원본 바인딩만 접지로 허용한다.

새로운 접촉 조회 경로에서도 실제 접지가 없으면 현재 SupportSurface를 남기지 않는 규칙을 유지해야 한다. 매핑의 구조적 IsValid, 현재 물리 가용성 IsAvailable과 실제 GroundState.IsGrounded는 서로 다른 사실이다.

## Task 010 당시 검증 결과와 현재 문서 확인

Task 010 후의 문서화 작업은 소스/설정/테스트 코드와 아래 저장 결과를 대조했으며 테스트를 재실행하지 않았다. 이 절의 당시 기록과 이번 Task 011 실행 결과를 구분한다. 로컬 Logs 파일은 Git 제외 경로이므로 다른 체크아웃에서는 존재하지 않을 수 있다.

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

## Task 010 지원 한계와 Task 011 계획 이력

이 절은 Task 010 종료 시점의 지원 범위와 후속 계획을 보존한다. 아래 계획 중 실제 투영 Collider 생성과 수명 관리는 Task 011에서 구현했으며 현재 제약은 뒤의 Task 011 절을 참고한다.

- 원본마다 명시적 깊이 하나를 지원한다. 비정형 지지면 최적 깊이, 깊이가 변하는 이동 지형과 Collider별 지지점은 추가 설계 및 검증 대상이다.
- 동일 GameObject의 복수 Collider를 지원한다. 복잡한 부모/자식 지형 소유 계층은 지원하지 않는다.
- ID 작성과 복제 인스턴스 구분은 호출자/레벨 작성자의 책임이다. 자동 GUID 발급, 중복 자동 교정, 저장 파일 마이그레이션은 없다.
- 원본 목록 범위를 호출자가 제공한다. 원본 생성/파괴 및 씬 로드 수명 주기를 관리할 주체는 추후 연결해야 한다.
- Task 011에서는 원본 데이터로부터 별도 투영 Collider를 만드는 주체가 검증된 전체 원본 목록, 표현 연결/해제 및 가용성 확인을 담당해야 한다. 여러 원본이 겹칠 때의 후보 선택과 재연결 조건도 별도 검증이 필요하다.
- 실제 투영 형상 생성, 차원 전환, 레이어 전환, 플레이어 깊이 정렬, Collision Manager 및 Physics Coordinator는 구현하지 않았다.

### Task 010에서 정리한 Task 011 착수 항목

다음은 Task 010 당시 향후 구현/검증 대상으로 남긴 항목이다. 현재 완료 여부는 뒤의 Task 011 구현 및 Task 012 연결 절에 구분한다.

1. 지원할 원본 Collider 형식과 회전/스케일의 투영 형상 규칙을 정하고, 원본과 분리된 X=0 표현을 생성한다. Unity 3D Rigidbody/Collider 기반 프로젝트이며 이 문서는 Collider2D 도입을 결정하지 않는다.
2. 월드 Y/Z 배치 및 원본 Transform/Collider 보존을 검사한다. 기본 씬 발판에는 명시적 깊이가 아직 없으므로 기준점 작성/등록 범위를 먼저 정한다.
3. 전체 원본 범위의 고유 ID, 다중 Collider 및 비활성 원본을 전달하고 표현 생성 후 `TryBindProjection`에 연결한다. 표현 제거 시 Unbind 또는 매핑 수명 종료를 수행한다.
4. 생성된 표현은 현재 SourceIdentity 직접 조회와 자동 호환되지 않는다. 접촉에서 매핑 원본 후보를 읽는 담당 주체, 다중 원본 선택 규약과 기존 히스테리시스 보존 조건을 설계한다.
5. 원본 ID/깊이 변화 시 스냅샷 무효화와 명시 재연결, 원본/표현 비활성화/파괴, 씬 재로드와 원본 집합 변경 시 재구성을 검증한다. 현재 데이터 구조가 Y/Z 전체 형상 변경까지 감시하는 것은 아니다.
6. 투영 형상 테스트와 기존 회귀 테스트를 실행한다. Task 010의 38개 데이터 검사가 생성된 형상의 충돌 정확도를 증명하지는 않는다.

차원 전환, 충돌 레이어 전환, 플레이어 깊이 정렬, Coordinator의 구현 범위와 실행 순서는 이후 작업에서 별도로 확정해야 한다. 여기서 미래 설계의 구현 완료를 주장하지 않는다.

### 문서 통합 확인

기존 Task 010 문서의 파일 이력, ID 분석, 깊이 규약, SourceData/Mapping API, 실패 및 수명 정책, SupportSurface 호환성, 테스트 수치/실행 ID/실패 수정 이력, Console 기록, 해시 감사, 재현 절차와 지원 한계를 모두 현재 문서에 유지했다. 반복 내용을 보관하는 별도 Task010 Markdown은 남기지 않는다.

Task 010 후 문서화에서는 클래스/메서드 이름, C# 초기값 및 Bootstrap 직렬화 값과 테스트 fixture/저장 결과를 대조했다. 당시 세 문서의 상대 링크와 코드 블록, 공백 및 `git diff --check`를 확인했고 문서 밖 180개 파일은 문서화 시작 시점과 SHA256이 같았다. 그 문서화 작업은 Docs 안의 세 문서 생성 및 이전 문서 통합에 한정됐으며 테스트/Console을 재검증한 것은 아니었다.

원본 프로젝트 `G:\KDT_Unity\DimensionTraveler`는 수정하지 않았다. Git은 상태/기록/차이 읽기에만 사용하며 브랜치, 커밋, Push, Pull, 병합과 기록은 변경하지 않는다. Task 010 당시 작업 시작 커밋과 추적 파일 SHA256은 `Logs/Task010/`에 보관한다.

Unity 작업에는 `using-unity`의 `unity-cli.md`, `build-run-test.md`, `integration-advanced.md`, `unity-pipeline.md` 및 설치된 Pipeline의 `commands/build-and-compilation.md`, `commands/editor-lifecycle-and-observability.md`, `commands/runtime.md`, `connectivity.md` 지침을 참고했다.

## Task 011 — 별도 BoxCollider 생성과 관리

### 지원 범위와 범위 계산

`BoxProjectionGeometry.ValidateSource`는 명시적으로 등록한 원본 Collider의 지원 여부를 검사한다. 정적 BoxCollider만 생성 대상으로 삼으며 다음 입력은 명확한 `ProjectionGeometryStatus`로 제외한다.

| 상태 | 제외 조건 |
| --- | --- |
| `MissingCollider` | null 또는 파괴된 Collider |
| `UnsupportedCollider` | Mesh/Sphere/Capsule/Terrain 등 BoxCollider 외 형상 |
| `Trigger` | 원본이 Trigger |
| `DynamicBody` | Rigidbody 또는 ArticulationBody가 연결됨. kinematic도 제외 |
| `RotatedTransform` | 원본 또는 부모 중 identity가 아닌 localRotation이 있음(0.0001도 수치 허용치) |
| `InvalidScale` | 계층의 localScale 성분이 0 이하 또는 NaN/Infinity |
| `InvalidGeometry` | 유효하지 않은 center/size, 계산 결과의 비유한 범위 |
| `InvalidThickness` | 비유한 값, 0/음수 또는 정상 float 반너비를 보존할 수 없는 극소 두께 |

회전된 부모와 반대 회전 자식의 상쇄도 지원하지 않는다. 전체 계층이 회전되지 않고 양의 스케일인 범위를 택해 계층 shear나 음수 스케일의 잘못된 AABB 근사를 피한다. Task 010의 깊이 메타데이터가 회전 기준점을 읽을 수 있다는 사실과, 이번 생성기가 회전 형상을 지원한다는 주장은 다르다.

`TryCalculate(source, thickness, out bounds, out status)`는 다음 계산을 한다.

```text
worldCenter = source.transform.TransformPoint(source.center)
worldSize   = source.size * source.transform.lossyScale   // 성분별 곱
projected.center = (0, worldCenter.y, worldCenter.z)
projected.size   = (thickness, worldSize.y, worldSize.z)
```

지원 범위에서는 실제 월드 Y/Z 범위와 일치한다. Collider.center, 원본의 scale, 부모의 position/scale을 모두 포함한다. 비활성 Collider의 bounds가 비어 있어도 순수 계산은 가능하며 실제 생성 여부는 원본 데이터의 IsAvailable로 따로 판단한다. 생성/갱신은 원본 Transform, center, size, enabled, isTrigger와 layer를 변경하지 않는다.

두께 기본값은 1m다. `TrySetThickness`는 유효 값만 저장하며 잘못된 입력을 자동 Clamp하지 않는다. native float 반너비가 subnormal로 내려가지 않도록 최소 두께는 2.3509887e-38m로 제한한다. 직렬화 필드가 잘못된 경우 Refresh는 실패하고 이전 생성 표현도 정리한다. 기존 정상 두께를 바꾸는 setter 요청이 실패한 경우에는 이전 값이 유지된다.

### 생성 오브젝트와 소유권

```text
WorldProjectionGenerator가 붙은 관리 객체  // 원본 계층과 별개
ProjectedGeometry_<관리 객체 이름>         // 같은 Scene의 독립 루트, 월드 identity pose
├── Projected_<원본 ID>_<디버그 번호>       // BoxCollider 하나
└── Projected_<원본 ID>_<디버그 번호>       // 같은 원본의 다른 BoxCollider
```

원본 Collider마다 별도 BoxCollider를 하나 만든다. 중심 X=0, rotation=identity, scale=one, Collider.center=zero이며 size에 계산한 월드 크기를 기록한다. 원본/관리 객체의 자식으로 두지 않으므로 해당 부모의 이동/스케일이 투영 표현에 상속되지 않는다. 이름은 디버그용이며 참조/매핑으로 식별한다.

루트와 생성 객체는 `HideFlags.DontSave`로 씬에 저장하지 않는다. 관리자가 비활성화/파괴될 때 자신이 만든 표현과 매핑만 정리한다. 생성 루트나 표현 아래에 다른 시스템이 둔 자식은 삭제 전에 부모에서 분리해 보존한다. 플레이 중 Destroy는 프레임 끝에 완료되므로 제거 시 먼저 객체를 비활성화해 물리 참여를 즉시 중단한다.

### 생성, 명시적 갱신과 수명 검사

| API/콜백 | 동작 |
| --- | --- |
| `SetSources` | 명시적 Identity 목록을 복사. 형상 반영은 다음 Refresh에서 수행 |
| `TrySetThickness` | 검증된 두께 설정. 형상 반영은 다음 Refresh |
| `RefreshProjections` | 현재 목록/메타데이터/가용성/형상을 검사하고 생성 또는 기존 객체의 위치/크기 갱신, 필요 없어진 표현 제거 |
| `TryGetProjection` | 원본 Collider의 현재 유효한 단일 생성 BoxCollider 조회 |
| `RemoveProjection` | 해당 원본의 생성 표현과 바인딩 제거 |
| `PruneInvalidSources` | 이미 소유한 바인딩만 검사해 비활성/파괴/무효 원본 표현 정리 |
| `ClearProjections` | 모든 소유 표현/루트와 바인딩 제거, 충돌 활성 플래그 초기화 |
| `OnEnable` | 충돌은 기본 차단으로 초기화. Play에서는 Refresh, EditMode는 명시적 메뉴 실행 |
| `FixedUpdate` | Play에서 Prune만 실행. 실행 순서는 -200으로 Detector(-100)/Motor 준비보다 앞 |
| `OnDisable` / `OnDestroy` | Clear 실행 |

동일 원본을 반복 등록하거나 같은 목록을 반복 Refresh해도 하나의 원본 Collider에 표현을 중복 생성하지 않는다. 기존 객체를 재사용하고 달라진 Transform/size/filter만 기록한다. 일부 입력이 잘못되어도 나머지 유효한 Box는 생성하며 Refresh는 false를 반환한다. ID/깊이가 잘못되거나 중복된 원본은 생성하지 않는다.

매 프레임 Scene 전체를 검색하거나 Y/Z 형상을 추적하지 않는다. 수명 검사는 등록된 생성 표현에만 한정한다. 일반 자동 물리에서는 다음 준비 단계 전에 무효 표현을 제거한다. 독립 PhysicsScene의 수동 시뮬레이션 주체는 simulation 전에 Prune을 호출해야 한다. 비활성 원본이 다시 활성화되어도 자동 재생성하지 않으며 명시적으로 Refresh해야 한다.

원본 ID나 기준 깊이가 바뀌면 Task 010 스냅샷이 무효가 되어 Prune에서 표현을 제거할 수 있다. 명시적 Refresh는 현재 데이터로 재연결한다. Y/Z 이동이나 유효한 크기 변경은 자동 반영하지 않으므로 정적 지형의 작성값을 수정한 뒤 Refresh해야 한다. 움직이는/변형되는 런타임 지형을 지원한 것은 아니다.

Refresh는 새 원본 범위로 ProjectionMapping을 구성하고 이전 Mapping의 소유 표현 바인딩을 해제한다. 외부 시스템은 예전 Mapping 참조를 계속 사용하지 말고 생성기의 현재 Mapping을 읽어야 한다. 자동 물리 외에서 갱신 직후 물리 bounds/쿼리가 즉시 필요하면 호출자가 Physics.SyncTransforms 등 동기화 경계를 관리한다. 생성기는 전역 SyncTransforms나 Physics.Simulate를 호출하지 않는다.

### 양방향 매핑

Task 010 API는 그대로 재사용하고 `ProjectionMapping.TryGetProjections(sourceCollider, out representations)`만 추가했다. 이 역조회는 기존 검증된 바인딩에서 결과를 유도하며 별도 역방향 레지스트리를 만들지 않는다.

- 원본 ID → 원본 정보/Collider 목록/깊이: 기존 GetSourceStatus, TryGetSourceColliders, TryGetSourceDepth
- 원본 Collider → 투영 표현 목록: TryGetProjections
- 생성기의 원본 Collider → 단일 소유 BoxCollider: TryGetProjection
- 투영 Collider → 원본 Collider/ID/깊이: TryGetProjectionSources의 ProjectionSourceData

여러 Box가 같은 Identity에 속하면 ID/기준 깊이는 공유하되 각 원본 Collider에 별도 표현을 연결한다. 매핑에 등록하지 않은 Collider는 원본 표현으로 역조회되지 않는다. 개별 생성 표현은 원본 하나지만 Task 010의 여러 원본 후보 표현을 담는 일반 매핑 규약은 유지한다.

### 물리 충돌 분리

`SetProjectionCollisionsEnabled(bool)`가 생성 표현의 충돌 정책을 관리한다. 생성 Collider의 enabled나 isTrigger로 개발용 충돌 on/off를 구현하지 않는다.

| 상태 | GameObject 레이어 | Collider 필터 | 결과 |
| --- | --- | --- | --- |
| 생성 직후/기본 | 2, Ignore Raycast | includeLayers=0, excludeLayers=모든 레이어, layerOverridePriority=64 | Collider는 활성이고 매핑/명시 쿼리는 가능하지만 접촉 차단. 기존 기본 GroundDetector 탐색에서도 제외 |
| 명시적 개발용 활성화 | 8, WorldProjection | includeLayers=0, excludeLayers=0 | 기존 충돌 행렬이 허용하는 일반 3D 접촉 가능 |

사용자 레이어 8이 비어 있음을 확인하고 WorldProjection 이름만 할당했다. 전역 Physics Layer Collision Matrix와 원본 레이어는 변경하지 않는다. Unity Save Project가 TagManager를 현재 직렬화 버전 3으로 저장하면서 빈 rendering-layer 꼬리 항목 정리와 m_MigratedRenderPipelines 기본 필드도 기록했다. 기존 이름 있는 레이어와 렌더링 레이어의 의미/인덱스는 보존했다.

레이어가 누락되면 Refresh는 실패한다. 기본 상태에서는 Collider를 꺼서 생성과 매핑을 감추지 않고, 명시적인 레이어 2 쿼리로 물리 형상이 존재함을 검사할 수 있다. 개발용 활성화는 차원 전환이 아니며 원본은 계속 기존 3D 물리에 남는다. 향후 Coordinator로 제어 책임을 넘길 수 있는 단일 정책 API만 마련했다. Collider Layer Overrides 규약은 [Unity Collider.excludeLayers](https://docs.unity3d.com/ja/current/ScriptReference/Collider-excludeLayers.html), [Collider.includeLayers](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Collider-includeLayers.html)를 참고했다.

### Inspector, 진단과 Gizmos

| 직렬화 필드 | 기본값 | 의미 |
| --- | --- | --- |
| `sourceIdentities` | 빈 배열 | 전체 원본 범위. 비활성 원본도 포함해 ID 충돌을 검사 |
| `projectionThickness` | 1 | X 충돌 두께 |
| `drawGizmos` | true | Scene View 개발용 표시 |
| `lastReport` | 빈 문자열 | 마지막 명시적 Refresh의 수락/거부 이유 |

지원하지 않는 형상과 메타데이터는 LastReport에서 확인한다. 매 프레임 Console 경고를 출력하지 않는다. Prune은 자동 상태 정리이며 마지막 Refresh 보고서를 새 경고로 반복하지 않는다.

Gizmos는 X=0 평면, 생성 Collider의 cyan wire bounds, 원본 bounds 중심과 투영 중심의 대응 선을 표시한다. Editor Handles.Label로 원본 ID와 원본 깊이 X를 함께 표시한다. 런타임 UI나 새 렌더링 시스템은 없다.

직접 확인하는 방법:

1. Bootstrap 씬의 별도 빈 객체에 WorldProjectionGenerator를 추가한다. 원본 아래에 생성 루트를 둘 필요가 없다.
2. 정적이고 회전되지 않은 Box 발판의 SupportSurfaceIdentity에 고유 ID와 명시 깊이 기준점을 작성한다. 기존 Bootstrap 발판은 아직 hasProjectionDepth=false이므로 테스트용 복제나 별도 객체에서 설정한다.
3. Source Identities에 원본 Identity를 등록하고 컴포넌트 메뉴 `Projection/Refresh`를 실행한다. PlayMode에서는 OnEnable에서도 생성한다.
4. Scene View의 Gizmos를 켜고 생성 bounds, 대응 선, ID/깊이와 X=0 평면을 확인한다. 기본 Collider.enabled=true, layer=Ignore Raycast이고 기존 플레이어 접촉은 차단돼야 한다.
5. 물리 검증용으로만 `Projection/Enable collisions (development)`를 실행하고 X=0 위의 Rigidbody를 낙하시킨다. `Projection/Disable collisions`로 다시 차단한다.
6. 두께/원본 작성값을 바꾼 뒤 Refresh를 호출한다. 원본 비활성화/파괴 후 다음 물리 준비 또는 명시 Prune에서 표현이 사라지는지 확인한다. `Projection/Clear` 및 관리자 비활성화로 정리한다.

기존 Prototype_Bootstrap 씬과 프리팹은 변경하지 않는다. 자동화 테스트는 독립 PhysicsScene에서 오브젝트를 생성/정리하며 개발용 시각 확인도 저장하지 않는 Play 객체로 수행한다.

### Task 011 검증 결과

변경 전 기존 325개 전체가 통과했다. 신규 최종 단독 실행은 EditMode 33개, PlayMode 11개, 총 44개 모두 통과했다. 최종 전체 실행은 **369/369 통과**, 실패/건너뜀/불확정 0개다. 변경 전 325개의 테스트 이름과 결과를 대조해 누락 0개와 회귀 실패 0개를 확인했다.

| 구분 | 기존 | 신규 | 최종 통과 |
| --- | ---: | ---: | ---: |
| EditMode | 193 | 33 | 226 |
| PlayMode | 132 | 11 | 143 |
| 전체 | 325 | 44 | 369 |

신규 최종 실행 ID는 `a6ab31d54bbf4a0b8bccd0a2771ddb82`, 전체 최종 실행 ID는 `c178903006af4686b0177be86a932c41`이다. 실행 증거는 `Logs/Task011/`의 BaselineResults, FocusedVerifiedResults, FullFinalResults, RegressionComparison, CompileResult JSON에 보관한다.

저장하지 않는 Bootstrap Play 객체 2개로 Scene View의 투영 bounds, X=0 평면, 대응 선과 ID/깊이 라벨을 직접 확인했다. [Gizmos 캡처](../Logs/Task011/ProjectionGizmos.png)를 저장했으며 프레임 수 증가와 playerLoopTicking=true도 확인했다. Play 종료 후 이전 Scene View를 복원했고 임시 원본/관리 객체/생성 루트의 잔존 수는 0이다. 씬 파일에 이 개발용 객체를 저장하지 않았다.

Task 011 시작 시점의 추적 파일 183개를 SHA256으로 대조했다. 기존 파일 중 변경은 ProjectionMapping.cs, 이 문서와 TagManager.asset뿐이다. 기존 PlayerMotor/GroundDetector/SupportSurface 선택, 기존 325개 테스트 코드, 씬/프리팹, 어셈블리/패키지 및 DynamicsManager 설정은 시작 바이트를 유지한다.

최종 Unity Console은 **오류 0개, 경고 0개**, compilationFailed=false다. 기록 버퍼에는 수정 전 NUnit 타입 오류 2건과 임시 레이어 저장 도구 오류 3건이 남아 있으며 현재 Console과 구분한다. Console을 직접 비우지 않았다. PlayMode는 stopped, sceneDirty=false, runInBackground=false, autoTick=false로 종료했고 Scene View 상태도 복원했다. 최종 Console/Editor 상태와 이력은 ConsoleFinal, ConsoleSinceStart, EditorFinal JSON에 보관한다.

EditMode는 center/부모 position/scale을 포함한 정확한 Y/Z 범위, 같은 Y/Z의 다른 원본 X, 원본 비변경, 잘못된 두께, Trigger/회전/지원하지 않는 형상/동적 body, 다중 Box, 중복 방지, 양방향 조회, 명시적 범위/두께/깊이 갱신, 등록 해제, 비활성/파괴/잘못된 메타데이터 및 소유권 정리를 검사한다.

PlayMode는 실제 BoxCollider의 월드 위치/크기, 기본 활성 Collider의 명시 쿼리와 접촉 차단, 개발용 활성화 후 실제 지지 및 재차단, 원본과의 접촉, 두 이동 모드의 기존 Motor 이동/점프/접지, 자동 수명 검사, 실제 프레임을 기다린 파괴, 반복 생성/정리 및 다중 원본 Collider 중 하나만 파괴되는 경우를 검사한다.

작성 중 NUnit 컬렉션 제약식의 타입 오류를 수정했다. 첫 테스트 실행의 EditMode 2건은 Auto Sync가 꺼진 상태에서 이전 물리 bounds를 관측해 실패했으며, 검사 시점에 Physics.SyncTransforms를 명시해 기대 범위를 유지했다. 추가 극소 두께 테스트는 native 반너비의 0 처리 가능성을 드러내 수치 검증을 보완했다. 기존 325개 테스트의 코드/기대값은 변경하지 않았다.

레이어 저장 준비 과정에서 persistent TagManager 객체에 일반 객체 직렬화 API를 사용해 오류를 기록했다. 해당 임시 도구를 Unity Save Project 경로로 수정해 저장했고, 이 도구는 Logs에만 있다. 수정 전 오류 기록은 보존하며 최종 Console 상태와 구분한다.

### Task 011 종료 시 한계와 Task 012 연결 이력

아래는 Task 011에서 남긴 후속 항목이다. 접지 원본 연결과 개발용 물리 분리는 Task 012에서 구현했으며 현재 한계는 뒤의 Task 012 절을 참고한다.

- 지원 형상은 정적, 회전 없는 양의 스케일 계층의 BoxCollider다. 회전/동적/메시/변형 형상의 근사 생성은 하지 않는다.
- Geometry는 명시적 Refresh만 따른다. 자동 검사는 가용성/기존 바인딩 정리이며 이동 지형 추적이 아니다.
- 기본 차단은 현재 프로젝트의 기본 쿼리 마스크와 Collider 레이어 정책을 기준으로 검증했다. 외부 시스템이 레이어 2를 포함한 쿼리나 생성 Collider 설정을 직접 바꾸면 그 시스템이 책임져야 한다.
- 개발용 충돌 활성화 시 기존 GroundDetector가 일반 Collider로 물리 접촉할 수는 있지만, 그 접촉의 원본 ID/깊이를 자동 선택하는 연동은 없다. 생성 표현에는 SupportSurfaceIdentity를 복제하지 않는다.
- Task 012에서는 접촉한 투영 Collider에서 현재 Mapping을 통해 원본 후보를 조회하고, 현재 SupportSurface와 원본 ID의 관계를 정의해야 한다. 실제 접지 해제 시 발판도 해제하는 규칙, 기존 순위/히스테리시스와 점프 동작을 유지하며 검증해야 한다.
- 차원 전환, 플레이어 X 정렬, 충돌 예외 관리자와 Physics Coordinator는 여전히 구현하지 않았다. 여러 원본 깊이가 동일 Y/Z로 겹칠 때의 게임플레이 선택은 이번 생성/매핑 검증 범위가 아니다.

### Task 011 파일 변경 목록

추가:

- `Assets/_DimensionTraveler/Scripts/World/BoxProjectionGeometry.cs`와 `.meta`
- `Assets/_DimensionTraveler/Scripts/World/WorldProjectionGenerator.cs`와 `.meta`
- `Assets/_DimensionTraveler/Tests/EditMode/ProjectionGenerationTests.cs`와 `.meta`
- `Assets/_DimensionTraveler/Tests/PlayMode/ProjectionGenerationPhysicsTests.cs`와 `.meta`

수정: `Assets/_DimensionTraveler/Scripts/World/ProjectionMapping.cs`, `ProjectSettings/TagManager.asset`, `Docs/WorldProjection.md`.

별도 Task 설계 문서는 만들지 않았다. 임시 검증 스크립트/실행 JSON/이미지만 기존 Git 제외 경로인 `Logs/Task011/`에 보관한다. 원본 프로젝트와 Git 브랜치/기록은 변경하지 않았다.

## Task 012 — 투영 접촉과 원본 SupportSurface 연결

### 책임과 데이터 경로

GroundDetector는 실제 접촉 기록에서만 후보를 만들며, Probe만으로 접지하지 않는다. 기존 GroundContactRules, SupportFootprint와 SupportSurfaceSelector를 재사용한다. 법선 0.65, 상승 속도 0.1m/s, 기본 13개 샘플 및 15%포인트 히스테리시스는 변경하지 않았다. PlayerMotor와 이동/점프 설정도 그대로다.

```text
실제 투영 Collider 접촉
→ ProjectionColliderLink.Owner
→ 생성기의 현재 Mapping.TryGetProjectionSources(접촉 Collider)
→ 단일 원본, 실제 소유 표현, 원본 가용성 및 충돌 활성 상태 확인
→ 접촉 Collider의 기존 발자국 샘플 평가
→ 원본 식별을 담은 SupportSurface
→ 기존 SupportSurfaceSelector
```

ProjectionColliderLink는 생성된 표현마다 하나 붙는다. 원본 ID를 새로 만들거나 복제하지 않으며 SourceData도 별도 등록하지 않는다. TryGetSourceData는 현재 매핑과 원본을 조회하고 TryGetContactSource는 활성 충돌 표현인지까지 검사한다. 생성기의 Mapping 교체, 원본 누락/중복 ID, 무효 깊이, 비활성/파괴 원본과 등록 해제를 매번 반영한다.

현재 생성 표현은 원본 Collider 하나에 대응한다. 한 표현에 여러 원본 데이터를 수동 바인딩하면 접지 연결은 거부한다. 일반 ProjectionMapping의 다중 후보 저장 규약은 유지하지만, 그중 하나를 임의로 선택하는 정책은 추가하지 않았다.

### SupportSurface의 실제 Collider와 원본 정보

| API | 일반 원본 접촉 | 투영 접촉 |
| --- | --- | --- |
| `Collider`, `Transform` | 실제 원본 물리 표현 | 실제 접촉한 투영 물리 표현 |
| `IsProjected` | false | true |
| `Id`, `HasExplicitId` | 기존 Describe 규약 | 매핑 원본 SurfaceId, true |
| `SourceCollider` | 실제 Collider | 매핑 원본 Collider |
| `SourceIdentity` | 같은 객체의 Identity | 매핑 원본 Identity |
| `TryGetSourceDepth(out depth)` | 명시 깊이 설정이 있으면 조회 | 매핑 원본 기준점의 월드 X |
| `HasValidSourceMapping` | false(투영 매핑 아님) | 현재 원본/표현/소유권/ID/깊이와 활성 상태 확인 |

예를 들어 접촉 Collider의 X가 0이어도 원본 깊이는 -5, +5, -10 등 실제 기준점 값이다. 원본 Collider나 Identity를 투영 객체에 붙여 원본인 것처럼 위장하지 않는다.

투영 스냅샷의 IsValid는 캡처한 접촉과 현재 매핑 유효성을 함께 요구한다. 매핑이 무효가 되면 SourceCollider/SourceIdentity는 null이고 깊이 조회는 false다. Id 문자열은 과거 값으로 남을 수 있으므로 현재 접지 여부는 새 GroundDetector.State로 판단한다. 이 State는 공중에서 default SupportSurface를 반환한다. 코요테 기회와 버퍼 요청을 위해 과거 지지 발판을 유지하지 않는다.

### 선택 규칙과 중첩 표현

투영 접촉도 샘플 점수 → 원본 bounds 중심의 X 거리 → 원본 ID → 원본 ColliderKey 순서를 사용한다. 명시적 기준점 깊이는 데이터 조회용이며 기존 bounds 중심의 선택 거리 규칙을 바꾸지 않는다. ColliderKey는 원본 키를 써서 생성된 표현의 이름이나 등록 순서에 의존하지 않는다. 유지 이력은 이전의 실제 접촉 투영 Collider 참조다.

부분 중첩에서는 양쪽 실제 접촉이 유지된 상태의 단일 발판 전환과 작은 우위를 가진 기존 A 유지, 점프 후 새 착지에서 B 재선택을 검증했다. 완전 중첩은 등록 순서를 바꾼 두 조건 모두 실제 A/B 접촉이 관측됐고, 동률 A 선택 및 A 제거 후 B 재평가를 확인했다.

완전 중첩의 접촉점/콜백은 엔진과 상황에 따라 달라진다. 모든 중첩 Collider가 항상 같은 접촉점을 받는다고 보장하지 않는다. 테스트는 관측된 실제 접촉만을 기준으로 검사하며 샘플만 맞은 다른 원본을 후보로 추가하지 않는다. 현재 결과의 증거는 `Logs/Task012/FullOverlap_False.txt`, `FullOverlap_True.txt`에 있다.

### 접지 모드와 물리 분리

GroundDetector의 `geometryMode`는 기본 Original이고 `projectionGenerator`는 기본 null이다. 기존 Bootstrap은 필드 미직렬화 상태의 기본값으로 기존 3D 접지를 유지한다. Projected 모드에서는 지정한 생성기가 소유한 유효한 활성 투영 표현만 접지/Probe 후보로 허용한다. Original 모드에서는 Link가 있는 투영 표현을 제외한다.

`ConfigureGeometry`는 접지 기록, 이전 발판 및 Probe를 지우고 body를 깨우는 개발용 설정 훅이다. 물리 충돌 자체나 플레이어 위치를 바꾸지 않는다. 카메라 연출, 깊이 정렬 또는 실제 차원 전환 API는 아니다.

ProjectionPlayground는 이 모드 설정과 별도로 **해당 플레이어 Collider들만** 필터링한다.

| 개발 설정 | 플레이어 includeLayers | 플레이어 excludeLayers | 생성기 충돌 |
| --- | --- | --- | --- |
| 투영 테스트 | WorldProjection(8) | WorldProjection 외 모두 | 활성 |
| 원본 테스트 | 추가 없음 | WorldProjection | 기본 차단 |

각 Collider의 layerOverridePriority는 64다. 기존 Task 011 코드는 int.MaxValue를 지정했으나 실제 Unity 6000.7은 64로 제한함을 이번 실행에서 확인했다. 현재 상수 CollisionOverridePriority=64를 사용해 불필요한 반복 대입을 없앴다. [Unity 우선순위 규약](https://docs.unity.com/ko-kr/engine/6000.7/script-reference/unityengine/collider/layeroverridepriority)은 충돌하는 필터의 우선순위를 설명하며, 64 제한은 현재 Editor에서 직접 읽은 결과다.

설정 시 body에 연결된 자식 Collider들도(비활성 자식 포함) 수집하고 이전 include/exclude/priority를 저장한다. RestoreSetup/비활성화/파괴 시 원래 필터, 접지 모드와 생성기 충돌 플래그를 복원한다. 전역 Layer Collision Matrix와 원본 Collider 설정은 변경하지 않으며 Physics.IgnoreCollision 쌍도 만들지 않는다. 근접/겹친 원본과 투영 표현에서도 교차 접촉이 없는지, 복원 전후 전역 충돌 행렬이 같은지 테스트했다.

이는 한 개발용 플레이어와 해당 생성기를 위한 초기 환경 설정이다. 서로 다른 설정 컴포넌트가 같은 플레이어나 생성기의 정책을 동시에 소유하는 구성, 적용 뒤 새로 추가된 플레이어 Collider의 자동 편입은 지원하지 않는다. Collider를 추가하면 설정을 복원/재적용해야 한다. 실제 Physics Coordinator나 전환 중 예외 관리자는 구현하지 않았다.

### 수명 관리 보완

연결 컴포넌트에 소유 GameObject와 BoxCollider 참조를 보관하고 생성기는 그 연결을 소유 항목으로 관리한다. BoxCollider 또는 Link 컴포넌트만 파괴돼도 보관된 소유 객체 참조로 남은 객체와 바인딩을 정리할 수 있다. 원본 비활성/파괴, 투영 비활성/파괴, 매핑 해제와 Clear도 현재 State에서 즉시 제외하고 다음 생성기 준비 단계에서 물리 표현을 제거한다.

실제 물리 표현을 새로 생성하면 이전 Collider 접촉을 재사용하지 않는다. 새 실제 충돌 뒤에만 다시 접지한다. 명시적 수동 PhysicsScene 사용자는 기존 규약대로 Prune → Motor.Simulate → PhysicsScene.Simulate 순서를 지킨다.

### 개발용 씬과 확인 방법

새 씬은 [Prototype_Projection2D.unity](../Assets/_DimensionTraveler/Scenes/Prototype_Projection2D.unity)다. Bootstrap을 별도 파일로 복제해 기존 PlayerMotor, GroundDetector, InputReader, Input Actions 및 광원/카메라 구성을 재사용했다. 기존 Bootstrap 파일은 변경하지 않았다. 새 씬의 기존 바닥을 제거하고 다음 원본을 작성했다.

| 원본 | ID | 월드 위치 | 크기 | 투영 Z 범위 |
| --- | --- | --- | --- | --- |
| A | projection.demo.a | (-5, -0.5, -3) | (2, 1, 4) | -5~ -1 |
| B | projection.demo.b | (+5, -0.5, 0) | (2, 1, 4) | -2~2 |
| C | projection.demo.c | (-10, -0.5, +3) | (2, 1, 4) | 1~5 |

원본은 명시 깊이 기준점을 local zero로 설정했다. 플레이어 작성 위치는 (0, 2.5, -3.5), Test Movement Mode는 기존 TwoD다. Main Camera만 새 씬에서 X 방향으로 지형을 바라보도록 배치했다. 생성기와 ProjectionPlayground의 참조를 저장했으며 투영 객체는 Play에서 생성한다. 기존 Build Settings 목록은 변경하지 않았으므로 Editor 개발용 씬이다.

1. 이 씬을 열고 Play한다. A 위에 착지하며 Scene View Gizmos에서 Grounded, 현재 원본 ID와 깊이를 확인한다.
2. Game View에 포커스를 두고 A/D 또는 좌우 방향키로 월드 Z 이동한다. A→B→C 전환과 각 구간의 Space 점프를 확인한다. Gamepad leftStick/buttonSouth도 기존 바인딩이다.
3. C 바깥으로 이동해 떨어지면 접지와 현재 원본 표시가 함께 해제돼야 한다. 다시 시작하려면 Play를 종료하고 재진입한다. 자동 리스폰은 추가하지 않았다.
4. 생성기 Gizmos는 평면/범위/원본 대응을 표시하고 Playground는 플레이어 위에 현재 접지/ID/깊이를 표시한다. 별도 런타임 UI나 새 렌더링 시스템은 없다. Game View에서 투영 wire를 보려면 Editor Gizmos도 켠다.
5. 원본 물리 비교는 별도 실행 전 Playground의 Projected Test Mode를 끄고 기존 PlayerMotor의 Test Movement Mode를 ThreeD로 설정한 뒤 원본 위에 플레이어를 작성 배치해 검사한다. 플레이 중 자동 차원 전환이나 깊이 정렬을 수행하는 기능은 없다.

### Task 012 검증과 추가 확인 범위

변경 전 기존 369개 전체가 통과했다. 신규 최종 단독 실행은 EditMode 14개, PlayMode 20개 모두 통과했다. 최종 전체 실행은 **403/403 통과**, 실패/건너뜀/불확정 0개다. 기존 369개의 이름과 상태를 대조해 누락 0개와 회귀 실패 0개를 확인했다.

| 구분 | 기존 | 신규 | 최종 통과 |
| --- | ---: | ---: | ---: |
| EditMode | 226 | 14 | 240 |
| PlayMode | 143 | 20 | 163 |
| 전체 | 369 | 34 | 403 |

신규 최종 실행 ID는 `daa1778dde044e72973d6cadb5a3129f`, 전체 최종 실행 ID는 `467555de706f46879357a237d9b60d84`다. BaselineResults, FocusedFinalResults, FullFinalResults 및 RegressionComparison JSON을 `Logs/Task012/`에 보관한다. 첫 통합 실행은 native 우선순위가 64로 제한되는 것을 int.MaxValue와 비교한 2건이 실패했으며 실제 지원값을 명시하고 재검증했다.

**실제 개발 씬 Play 검증도 수행했다.** 기존 InputReader와 자동 FixedUpdate/3D 물리를 사용하고 가상 게임패드를 주입했다. A→B→C의 접지 깊이 -5/+5/-10, 각 구간 점프 중 해제와 착지 복구, X=0 유지를 9개 체크포인트로 확인했으며 PlayerLoop 프레임은 2192개 전진했다. C 밖의 Z=5.588207에서는 grounded=false, supportValid=false, X=0을 확인했다. 이는 사람의 직접 조작이나 물리 하드웨어 입력 검증이 아니다.

실행 증거는 `LivePlayVerified.txt`, `LivePlayVerifiedResult.json`, `LiveWalkOff.txt`에 있다. [실제 C 접지 Gizmos 캡처](../Logs/Task012/ProjectionPlayground.png)에는 현재 원본 ID와 깊이 -10이 표시된다. 첫 임시 입력 스크립트는 초기 가상 입력 후 대기가 시간 초과됐고, 입력을 자동 Input System 갱신에 맡기고 초기화 프레임을 확보한 뒤 동일 Runtime 코드에서 통과했다. 해당 임시 스크립트의 기록 형식/괄호 오류도 Logs 안에서 수정했으며 테스트 결과 파일을 수동 조작하지 않았다.

최종 Unity Console은 오류 0개, 경고 0개, compilationFailed=false이며 기록 버퍼에도 error/warn=0이다. Console을 직접 비우지 않았다. PlayMode는 stopped, sceneDirty=false, runInBackground=false, autoTick=false이며 Scene View를 복원하고 생성 루트 잔존 수 0을 확인했다. 개발 씬은 저장된 EditMode 상태로 열려 있어 수동 확인에 사용할 수 있다.

원본 프로젝트, 기존 Bootstrap 씬과 기존 369개 테스트는 변경하지 않았다. Unity가 자동 갱신한 Mobile_RPAsset은 작업 시작 바이트로 복원했다. 추적 파일 191개를 시작 해시와 대조한 결과 변경은 Runtime 3개와 문서 2개뿐이며, 신규 파일은 씬/연결/개발 설정/테스트와 해당 .meta 10개다. 최종 변경 파일 감사와 Console/Editor 기록도 `Logs/Task012/`에 보관한다.

EditMode는 실제/원본 Collider 분리, X=0과 명시 원본 깊이 구분, 다중 Box의 같은 ID/다른 키, 등록 순서에 무관한 기존 선택, 접촉 후 ID 누락/중복/깊이 무효/매핑 해제/비활성/파괴와 오래된 참조 차단, 단일 표현 다중 원본 거부 및 비활성 충돌 표현의 데이터/접촉 구분을 검사한다.

PlayMode는 실제 단일 접지와 이동/가감속/가변 점프, 부분 연결과 중첩/착지 재평가, 완전 중첩 실제 접촉/선택/제거, Sleep 중 원본/표현/컴포넌트 제거 및 매핑 해제, 재생성 후 새 접촉, 잘못된 모드/Probe만 있는 공중, 근접 원본과 복합 플레이어의 충돌 분리/복원, 코요테와 만료 후 실제 하단 착지 버퍼를 검사한다. 기존 테스트 기대값을 변경하지 않았다.

Task 013에서는 실제 Dimension Controller 없이 정적 Box 범위의 추가 배치, 다양한 물리 프레임/플랫폼과 중첩 접촉 변동을 검증할 수 있다. 회전/동적/비정형 지형, 하나의 표현에 여러 원본 후보를 고르는 규칙, 빌드 실행과 사람의 실제 하드웨어 조작, 차원 전환/깊이 정렬/Physics Coordinator는 현재 검증 또는 구현 범위에 포함하지 않는다.

같은 PhysicsScene에서 여러 활성 생성기가 WorldProjection 레이어를 공유할 때의 플레이어별 물리 격리는 추가 검증 대상이다. 현재 접지 모드는 지정한 생성기만 허용하지만 개발용 Collider 레이어 필터 자체는 생성기 인스턴스를 구별하지 않는다. 이번 씬은 생성기 하나를 사용하고 자동화는 독립 PhysicsScene을 사용한다.

### Task 012 파일 변경 목록

추가:

- `Assets/_DimensionTraveler/Scripts/World/ProjectionColliderLink.cs`와 `.meta`
- `Assets/_DimensionTraveler/Scripts/Debug/ProjectionPlayground.cs`와 `.meta`
- `Assets/_DimensionTraveler/Tests/EditMode/ProjectionGroundingTests.cs`와 `.meta`
- `Assets/_DimensionTraveler/Tests/PlayMode/ProjectionGroundingPhysicsTests.cs`와 `.meta`
- `Assets/_DimensionTraveler/Scenes/Prototype_Projection2D.unity`와 `.meta`

수정: `GroundDetector.cs`, `SupportSurface.cs`, `WorldProjectionGenerator.cs`, `Docs/WorldProjection.md`, `Docs/GroundDetector.md`.

PlayerMotor, GroundContactRules, SupportFootprint, SupportSurfaceSelector, ProjectionMapping/ProjectionSourceData, 기존 씬과 테스트 및 전역 물리/레이어 설정은 변경하지 않았다. 어셈블리/패키지와 Git 브랜치/기록도 유지했다. 새 Task 설계 문서를 중복 생성하지 않았다.

## Task 012-B — 동높이 투영 발판의 내부 경계

### 결함과 기존 검증의 한계

별도 Box들이 같은 높이에서 겹쳐도 내부 모서리는 각각의 물리 형상에 남는다. Capsule이 새 Box의 모서리에 진입할 때 비스듬한 법선의 충돌 응답이 위쪽 속도와 수평 감속을 만들었다. 실제 씬의 A↔B, B↔C 두 번 왕복에서 상승 속도 최대 0.652185m/s, 상승량 0.028631m, None 37개 물리 단계와 최대 120ms 접지 해제가 관측됐다. Y 간격이나 GroundDetector의 잘못된 접지 누락은 아니었다.

Task 012의 이전 경계 테스트는 입력 0.1/목표 0.6m/s였고 실제 씬 확인도 이동 후 정지/점프 체크포인트를 관찰했다. 최대 속도 이동 중 모든 물리 단계를 검사하지 않아 이 결함을 잡지 못했다. [이전 진단](../Logs/Task012BoundaryDiagnostic/Diagnosis.md), CSV와 415개 결과는 그대로 보존한다. 기존 ProjectionBoundaryDiagnosticsTests는 CorrectInternalContacts=false인 **개선 전 대조군**으로 명시했으며, 기대값과 12개 사례의 결함 재현 의미는 유지했다.

### 격리된 A/B 실험

Runtime을 대체하기 전에 기존 Runtime 그대로 LocalPhysicsMode.Physics3D 씬에서 실험했다. 플레이어 Capsule 반지름 0.5/높이 2, 동일 Rigidbody/PlayerMotor 수치, 지면 규칙/13개 샘플/0.15 히스테리시스, 0.02초 물리 단계, 재질과 레이어 필터 및 원본 A/B/C 배치를 유지했다. 결과는 [Comparison.csv](../Logs/Task012B/Comparison.csv)에 원래 float의 round-trip 문자열로 기록했다.

- A: 기존 개별 Collider를 유지하고, 월드 접촉점과 동높이 이웃 범위로 확정한 내부 상단 모서리의 법선만 수직으로 보정했다. 접촉 삭제나 GroundState 대입은 하지 않았다.
- B: 같은 X/Y 단면에서 Z 구간이 겹치거나 정확히 맞닿는 Box만 묶어 연속 Box를 만들었다. 높이가 다르거나 실제 틈이 있으면 다른 그룹이다. 기존 GroundDetector의 Original 모드로 실제 연속 표면 접촉을 검사하고, 별도의 **실험용 논리 어댑터**에서 원본 Mapping 데이터, 개별 투영 범위 샘플과 기존 선택기를 사용했다. 따라서 B의 원본 선택은 현재 Projected GroundState에 통합된 기능이 아니다. 물리 Collider와 논리 원본을 나누는 추가 설계 비용을 확인하는 실험이다.

| 네 방향 중 최악값 | 격리 개선 전 | 실험 A | 실험 B |
| --- | ---: | ---: | ---: |
| 불필요한 양의 vy (m/s) | 0.6216336 | 0 | 0 |
| 불필요한 상승량 (m) | 0.0261867046 | 0 | 0 |
| 방향별 None 물리 단계 | 6 | 0 | 0 |
| 방향별 접지 상실 | 120ms | 0ms | 0ms |
| 목표 6에서 물리 후 최소 수평 속도 (m/s) | 5.287897 | 5.88228 | 5.88228 |

정상 단일 바닥에서도 기존 재질/중력/마찰 때문에 물리 처리 후 속도는 5.88228이다. 이를 6으로 강제하지 않는다. 보정 후 목표는 이 정상 바닥 기준에 비해 경계에서 추가 감속이 없는 것이다. 네 방향 모두 A/B의 정상 구간 최소/최대 속도가 5.88228로 같았다. 허용 오차는 속도와 중심 높이 각각 0.0001m/s, 0.0001m이며, None은 정수 0개로 검사한다. 숫자를 0으로 절삭한 것이 아니라 측정된 원래 값이 0이다.

추가 27개 실험 조합(개선 전/A/B × 벽, 0.25m 단차, 3m 구멍, 끝 낙하, 정지, 경계 점프, 원본 비활성화, 재생성, 완전 중첩)을 실행했다. [Safety.csv](../Logs/Task012B/Safety.csv)와 각 궤적 CSV가 근거다. 벽/단차는 막히며 구멍/끝은 실제 낙하했고, 0.12초 후 해제한 점프의 상승량은 모두 1.56444407m였다. 이는 즉시 해제한 최소 점프 높이 0.9m와 다른 기존 규약이다. 첫 실험 스크립트의 2m 구멍은 먼 벽이 캡슐을 받았고, 늦게 해제한 점프를 0.9m로 예상한 것도 부정확해 명확한 구멍 조건과 기존 점프 규약으로 실험 조건을 바로잡았다. Runtime 수치나 접지 기대값을 완화하지 않았다.

### 선정 비교

| 기준 | A: 접촉 보정 | B: 연속 표면 |
| --- | --- | --- |
| 실제 이동 결함 | 네 방향 해결 | 네 방향 해결 |
| 기존 GroundDetector 규칙 | 그대로 사용 | 물리 판정 재사용, 논리 어댑터 별도 |
| 원본 ID와 깊이 | 현재 Link/Mapping/SupportSurface 그대로 | 실험 어댑터에서 유지, 정식 API 통합 필요 |
| 정상 벽/단차/낙하 | 격리 실험 및 정식 물리 테스트 | 격리 실험 |
| 복잡도와 유지보수 | 생성기/등록 수명과 제한된 법선 처리 | 그룹 재생성 + 실제/논리 Collider 구분 + 후보 의미 재설계 |
| 비용 | 갱신 시 기하 검사, 접촉 시 스냅샷 검색 | 물리 형상 수 감소 가능, 그룹 갱신/논리 선택 비용 추가 |
| Physics Coordinator 연동 | 기존 Prune 뒤 스냅샷 준비 후 Simulate | 그룹 갱신 및 논리 후보 확정 단계 추가 필요 |
| 다중 원본/완전 중첩 | 개별 실제 접촉과 기존 선택 규칙 유지 | 공유 물리 접촉을 원본 후보로 해석할 정책 필요 |
| 제거/재생성 | 실제 Collider 참조와 스냅샷 갱신 | 실험용 그룹 재생성 확인, 정식 매핑 수명 추가 설계 |

**A와 실제 접촉 묶음 선갱신을 선정했다.** 실제 물리 개선 정도는 동등했고, A는 기존 원본별 실제 접촉과 선택 책임을 유지했다. 아래의 추가 알림 문제는 A 단독으로 해결되지 않아 GroundDetector의 실제 접촉 수집 순서를 함께 보완했다. B를 물리적으로 실패한 방식으로 판단하지 않는다. B의 논리 선택은 현재 GroundState 계약과 다르므로 범용 메시 병합이나 공유 원본 매핑을 Runtime에 미리 넣지 않았다. 성능 항목은 구조상 비교이며 대규모 벤치마크 결과가 아니다.

### 정식 구현 구조와 소유권

추가한 [ProjectionContactFilter.cs](../Assets/_DimensionTraveler/Scripts/World/ProjectionContactFilter.cs)는 생성기 하나가 소유하는 내부 IDisposable 클래스다. MonoBehaviour나 전역 ID 레지스트리가 아니다.

1. ProjectionPlayground의 `correctInternalContacts`/`CorrectInternalContacts`는 기본 true다. ApplySetup이 투영 모드일 때 생성기에 Rigidbody를 등록하고 토큰을 보관한다. false는 이전 결함을 비교하는 개발용 설정이다. setter 뒤 재적용하려면 ApplySetup을 호출한다.
2. WorldProjectionGenerator.RegisterProjectionPlayer는 같은 PhysicsScene의 플레이어 등록을 반환한다. 같은 body의 여러 등록은 참조 수를 세며 마지막 해제 때 정리한다.
3. 생성기 Prune/Refresh/Remove/Clear/충돌 활성 상태 변경 뒤 필터를 갱신한다. 유효한 단일 원본 매핑과 소유권을 가진 활성 정적 생성 Box만 수집한다. 비활성/파괴 body, Collider, Link, 등록 해제와 다른 씬을 제외한다.
4. 필요한 생성 Collider에만 hasModifiableContacts를 설정하고 이전 값을 저장한다. 등록 해제/원본 모드/제거 때 이전 값을 복원한다. 원본 Collider, 플레이어의 해당 플래그와 다른 생성기는 건드리지 않는다.
5. 메인 스레드에서 EntityId, PhysicsScene 값, Bounds, contactOffset과 이웃 배열을 불변 스냅샷으로 만들어 Volatile로 게시한다. 형상/플레이어가 같으면 기존 스냅샷을 재사용하며 동높이 이웃 계산은 변경 때만 한다.
6. Physics.ContactModifyEvent/ContactModifyEventCCD는 임의 스레드에서 실행될 수 있다. 콜백은 스냅샷과 ModifiableContactPair 값만 읽고 SetNormal만 호출한다. Unity 객체 조회, 생성/삭제, Transform 변경, Mapping이나 GroundState 조회, 물리 실행, 파일/Console 기록은 하지 않는다.
7. PhysicsScene, 등록된 body EntityId 및 해당 생성 Collider EntityId가 모두 일치해야 한다. 다른 body나 다른 생성기의 접촉은 같은 레이어여도 수정하지 않는다.
8. CCD 콜백은 Unity 문서상 법선이 반전되어 전달되므로 Collider 순서와 CCD 반전을 함께 고려해 지형→플레이어 방향으로 검사하고 원래 방향으로 되돌려 기록한다. 실제 CCD sweep 콜백과 Discrete/ContinuousDynamic 네 방향 통과를 테스트했다.
9. RestoreSetup, 비활성화와 파괴 때 등록 토큰을 해제한다. 생성기 파괴 시 빈 스냅샷 게시, 이벤트 해제와 플래그 복원을 수행한다. 원본 모드로 복원한 뒤 재등록하는 조건도 검증했다.

내부 경계 확정 조건은 다음과 같다.

- 실제 생성물은 정적/무회전/월드 단위 스케일 Box이고, 동일한 상단 높이 오차는 0.00001m 이하다.
- 지형→플레이어 법선이 기존 상향 법선 기준(0.65) 이상이고 Z 성분이 있는 상단 모서리여야 한다. 벽, 아랫면, X 모서리와 이미 수직인 정상 지지는 보존한다.
- 월드 접촉점은 상단 높이와 Z 끝에서 `발판 contactOffset + 플레이어 최대 contactOffset + 0.00001m` 이내다. X는 두 발판의 공통 폭 내부에 있어야 한다.
- 같은 높이 이웃이 해당 Z 끝 바깥까지 실제로 연장되고 그 끝과 겹치거나 정확히 닿아야 한다. 실제 양의 틈은 연결로 간주하지 않는다. 완전히 같은 범위 두 개만 있는 경우 바깥 모서리를 내부로 간주하지 않는다.
- 조건을 확정할 수 없으면 원래 접촉을 보존한다. 접촉점/분리 거리/마찰/탄성/속도는 바꾸지 않고 확정된 내부 모서리 법선만 상향으로 바꾼다.

### 접지와 원본 선택에 미치는 영향

GroundContactRules, SupportFootprint, SupportSurfaceSelector, SupportSurface와 PlayerMotor는 Task 012-B에서 변경하지 않았다. GroundDetector는 실제 접촉 묶음을 먼저 반영하도록 수집 순서만 보완하고, 기존 조건을 공유 RecordContact에 그대로 옮겼다. IsCurrentSupport의 분리/수명 검사와 점프 무효화도 유지한다. 실제 접촉이 기존 후보 평가로 들어갈 뿐 접지 강제 유지나 Probe 접지 승격은 없다. SourceCollider/Identity/깊이, 13개 샘플, 15%포인트 히스테리시스 및 기존 동률 규칙을 유지한다.

단순 걷기의 내부 경계에서는 실제 접지가 연속되고 원본 ID는 A→B→C로 전환된다. 점프와 진짜 낙하에서는 기존대로 IsGrounded=false/발판=default다. 완전 중첩은 개별 Collider와 원본 ID를 병합하지 않으며 기존 실제 접촉 선택과 제거 후 재평가 테스트를 유지한다.

### 추가 발견: 이전 발판 Exit와 새 발판 Stay 사이의 상태

A 단독 적용 후 물리 단계 완료 상태는 None=0이고 vy=0이었지만, 알림을 별도로 계측하자 실제 씬 두 번 왕복에 GroundedChanged(false)가 8회 발생했다. 예를 들어 Y=1/vy=0인 Z=-0.6242287에서 Exit(A)가 Stay(B)보다 먼저 처리됐다. 남은 B 캐시의 이전 접촉점은 수평으로 0.117645562m 이동해 기존 분리 한도 0.021m를 넘었고, 아직 B의 새 Stay가 처리되지 않아 잠시 후보가 없었다. 같은 물리 단계의 Stay 뒤에는 곧바로 정상 복구됐다. 이는 초기의 40~120ms 물리 들뜸과 다른 **콜백 중간 상태 문제**다. [실제 계측](../Logs/Task012B/LiveFramesWithEvents.csv)은 그대로 보존한다.

이전 발판의 실제 접촉 종료까지 통과 거리를 확장해 A/B를 다시 비교했다. [ComparisonEvents.csv](../Logs/Task012B/ComparisonEvents.csv)에서 A 단독은 방향당 1회, B의 단일 물리 표면은 0회였다. 그래서 A만으로 모든 상태를 해결했다고 확정하지 않았다.

Runtime 변경 전 격리된 ContactEvent 실험에서 **기존과 같은 조건으로 실제 접촉 전체를 먼저 갱신**하자, 288개 실제 물리 단계에서 None=0, 상승량=0, 해제 이벤트=0, 메인 스레드 밖 호출=0을 확인했다. 이후 GroundDetector에 UpdateContactBatch를 추가했다. 버퍼의 해당 body 실제 Enter/Stay/Exit를 모두 처리한 뒤 한 번 통지하고, 개별 MonoBehaviour 메시지에서도 같은 RecordContact 조건을 재사용한다. native 읽기 전용 버퍼를 고치거나 가짜 접촉을 만들지 않는다. OnCollisionStay가 이미 있어 접촉 보고를 받으므로 providesContacts 설정도 변경하지 않았다.

이는 물리 실행이나 시간/차원 전환을 관리하는 Coordinator가 아니다. 실제 contact 수집의 완결성을 보완한 것이며 속도/법선/캐시 허용 오차와 샘플 조건은 바꾸지 않았다. 자기 body와 PhysicsScene만 읽고 OnEnable/OnDisable에서 등록/해제한다. 향후 ContactEvent를 직접 구독하는 다른 시스템은 native 버퍼 처리 중간 상태를 완료 상태로 가정하지 말고, 이 Detector의 갱신/통지 이후를 사용해야 한다. API 근거는 [Physics.ContactEvent](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/physics/contactevent)이며 개별 메시지 이전의 실제 호출 순서도 현재 Editor에서 관측했다.

### 검증 기록과 지원 한계

신규 기하 EditMode 16개와 실제 물리 PlayMode 35개가 최종 집중 실행에서 통과했다. 이전 진단 12개, GroundDetector 53개, SupportSurface 50개, Projection 179개, PlayerMotor 34개 필터도 순서대로 재실행해 모두 통과했다. 필터는 중복되므로 개수를 전체 수에 더하지 않는다. 최종 전체 결과 및 실제 개발 씬 측정은 아래에 기록한다.

신규 물리 검증은 최대 속도 네 방향(Discrete/ContinuousDynamic), 경계 정지/가변 점프/착지, 닿는 발판, 벽/단차의 개선 전 궤적 비교, 실제 구멍/외곽 낙하, 원본/투영/Link 제거와 매핑 해제, 생성기 비활성화/재생성, 실제 접촉 복수 Collider, 기존 플래그 및 중복 등록 복원, 다른 생성기/미등록 body 제외, 실제 CCD sweep, 원본/투영 개발 모드 복원과 전역 행렬 비변경, 플레이어 파괴를 포함한다.

개발용 원본→투영 모드 테스트에서 같은 물리 단계에 X 위치 지정과 FreezePositionX 적용을 함께 하면 이전 깊이에 고정되는 동작을 관측했다. 테스트는 3D 상태에서 작성 위치를 한 물리 단계 확정한 뒤 2D 제약을 적용한다. 실제 차원 전환/플레이어 깊이 정렬을 이번 작업에서 구현하거나 수정한 것이 아니다. 향후 Dimension Controller/Physics Coordinator의 배치와 제약 적용 순서에서 검증해야 한다.

지원 범위는 같은 PhysicsScene에서 등록한 플레이어와 현재 정적 투영 Box의 동높이 Z 경계다. 회전/동적/비정형 지형, 다른 생성기 사이의 연속 보정, 여러 설정 주체가 같은 플레이어의 충돌 레이어 정책을 동시에 소유하는 구성은 지원하지 않는다. 콜백은 전역 이벤트이지만 적용은 소유권으로 제한하며 전역 충돌 행렬/중력/재질을 바꾸지 않는다. 대규모 지형, 다른 플랫폼/빌드, 다양한 contactOffset/시간 간격과 모든 CCD 접촉 순서는 미검증이다. 이웃 준비는 형상 변경 시 O(n²)이고 콜백에는 배열 검색 비용이 있으며, 대규모 성능 검증은 Task 013 대상으로 남긴다.

실험 코드/수치/원래 결과 JSON은 `Logs/Task012B/`에만 보관하고 실험 B 어댑터나 프로토타입 접촉 처리 코드는 Runtime에 넣지 않았다. 공식 API 근거는 [ContactModifyEvent](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/physics/contactmodifyevent), [CCD 반전 규약](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/physics/contactmodifyeventccd), [hasModifiableContacts](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/collider/hasmodifiablecontacts)이며 해당 6000.7 원문도 Logs에 보관한다.

### 최종 실행 결과

최종 전체 실행은 **466/466 통과**, 실패/건너뜀/불확정 0개다. 기존 415개의 이름/상태를 대조해 누락 0, 회귀 실패 0을 확인했다. 최종 실행 ID는 `de146c05167845aa9e9f9f6585bc1bf0`이며, [FullFinalResults.json](../Logs/Task012B/FullFinalResults.json)과 [RegressionComparison.json](../Logs/Task012B/RegressionComparison.json)을 보관한다. EditMode는 기존 240+신규16=256개, PlayMode는 기존175+신규35=210개다. 마지막 집중/관련 실행은 `Batch_*_Results.json`에 있다. 최대 속도 검사는 이전 발판의 실제 Exit까지 거리를 늘렸고 콜백 중간의 false 알림도 0으로 검사한다.

**정식 코드만 적용한 실제 개발 씬 검증도 완료했다.** 기존 InputReader에 가상 게임패드를 입력하고 자동 FixedUpdate/3D 물리로 두 번 왕복했다. 총 관찰 297개 물리 단계 중 이동 단계 279개에서 None=0, 양의 vy 최대=0, 중심 상승량=0, GroundedChanged(false)=0이었다. 최대 속도 구간 215개 단계의 물리 후 속도 최소/최대는 모두 5.88228m/s였다. [LiveResumedMetrics.json](../Logs/Task012B/LiveResumedMetrics.json), [원래 정밀도 CSV](../Logs/Task012B/LiveFramesResumed.csv), [결과](../Logs/Task012B/LiveResumedResult.json)가 근거다.

| 실제 개발 씬 측정 | 이전 진단 | 최종 |
| --- | ---: | ---: |
| 불필요한 상승 속도 최대 (m/s) | 0.652185 | 0 |
| 상승량 최대 (m) | 0.028631 | 0 |
| 걷기 중 None 물리 단계 | 37 | 0 |
| 방향별 접지 상실 최대 | 120ms | 0ms |
| A 단독 보정 후 발견한 콜백 해제 알림 | 8회 | 접촉 묶음 갱신 후 0회 |
| 정상 바닥 기준에 추가되는 감속 | 발생 | 없음 |

이후 실제 A/B/C에서 점프/공중 발판 해제/착지 복구 9개 체크포인트를 통과했다. 원본 깊이는 -5/+5/-10, 플레이어 X는 0이었다. PlayerLoop 렌더 프레임은 2207개 전진했고 별도 수동 Physics.Simulate나 플레이어 위치/속도 대입으로 씬을 움직이지 않았다. C 밖 Z=5.501019, Y=0.9607601에서는 grounded=false/supportValid=false/X=0을 확인했다. [점프/착지 기록](../Logs/Task012B/LivePlayVerified.txt), [낙하 결과](../Logs/Task012B/LiveWalkOffFinalResult.json)가 근거다. 이는 실제 Editor Play의 자동 입력 검증이며 **사람의 직접 조작/입력 장치 검증은 아니다.**

마지막 검증 도중 한 번 가상 입력이 중립으로 돌아와 목표 위치 대기가 시간 초과됐다. 해당 시점에도 물리 단계 530개에서 None과 상승은 0이었지만 왕복 완료로 세지 않았다. `LiveFramesVerified.csv`와 실패 실행 기록은 보존했다. 작업 재개 시 Editor는 새 세션/정지 상태였으며, 테스트 도구가 매 Input System 갱신 전 요청한 가상 상태를 다시 공급하도록 바꾼 뒤 두 번 왕복과 점프/낙하를 완료했다. InputReader나 Runtime 입력 처리는 바꾸지 않았다.

초기 컴파일에서 빈 스냅샷의 정적 필드에 대한 UAL0010/UAL0013 경고가 6개 기록됐다. 억제 속성 대신 생성기별 인스턴스 빈 스냅샷으로 바꿔 원인을 제거하고 집중 51개/전체 466개를 다시 통과했다. 이전 경고 기록은 `ConsoleWarningsSinceStart.json`에 보존했다. 재개 후 최종 Editor의 Console 오류/경고와 기록 버퍼는 모두 0, compilationFailed=false다. Console을 직접 비우지 않았다. Play stopped, sceneDirty=false, runInBackground=false, autoTick=false, 잔존 생성 Link 0개다. [최종 Console](../Logs/Task012B/ConsoleFinalResumed.json), [Editor 상태](../Logs/Task012B/EditorFinalResumed.json)를 참고한다.

### 변경 범위와 직접 확인 방법

Runtime 추가: `ProjectionContactFilter.cs`와 .meta. Runtime 수정: `WorldProjectionGenerator.cs`(등록/수명/스냅샷 갱신), `ProjectionPlayground.cs`(투영 테스트의 등록 토큰과 기본 true 옵션), `GroundDetector.cs`(실제 접촉 묶음 선갱신과 공유 RecordContact).

테스트 추가: `ProjectionContactFilterTests.cs`, `ProjectionContactFilterPhysicsTests.cs`와 각 .meta. 기존 `ProjectionBoundaryDiagnosticsTests.cs`는 이전 결함 대조군을 명시하는 설정만 추가했고 기존 기대값을 보존했다. 문서는 이 파일과 GroundDetector.md만 갱신했다. 원본 프로젝트, PlayerMotor/접지 조건/선택기/원본 데이터/Mapping/Link, 씬/프리팹, 전역 물리/레이어와 패키지/어셈블리는 작업 시작 해시를 유지한다. 기존 Task 012의 미커밋 변경을 포함해 보존했고 Git 기록 작업은 하지 않았다.

1. 저장된 Prototype_Projection2D를 열고 Play한다. ProjectionPlayground의 Correct Internal Contacts는 기본 true다. 설정을 바꾸면 Play를 다시 시작한다.
2. Game View에 포커스를 두고 A/D 또는 좌우 방향키로 A↔B와 B↔C를 왕복한다. Scene View Gizmos의 Grounded/source/depth를 확인한다.
3. 경계에서 정지/Space 점프/착지한 뒤 발판 밖으로 이동해 정상 낙하와 발판 해제를 확인한다. 자동 리스폰은 없으므로 다시 시작하려면 Play를 종료/재진입한다.
4. 개선 전 비교는 별도 실행 전 Correct Internal Contacts를 false로 한다. 접촉 수집 순서 보완은 유지되지만 실제 내부 모서리의 물리 들뜸은 다시 발생하는 대조 조건이다.

Task 013은 현재 정적 Box 범위에서 진행할 수 있다. 대규모 성능, 다양한 Fixed Timestep/contactOffset, 빌드/플랫폼과 사람의 직접 조작, 회전/동적/비정형 지형, 다른 생성기 사이의 경계 및 향후 전환/깊이 배치 순서는 추가 검증 대상으로 남긴다. ContactEvent는 활성 Detector마다 해당 body를 찾기 위해 헤더를 검사하므로 여러 플레이어의 대규모 비용도 측정해야 한다. 전체 Physics Coordinator나 실제 Dimension Controller는 구현하지 않았다.

## Task 013 — 최종 통합 검증

### 결과와 변경 범위

2026-12-18, Unity 6000.7.0f1에서 기존 **466/466**을 먼저 재실행한 뒤 신규 PlayMode **11/11**, 최종 전체 **477/477**을 확인했다. 최종 실행 ID는 `b04750233aa84313b9efb63d58bf1d0d`이며 실패/건너뜀/불확정은 모두 0개다. EditMode 256개와 PlayMode 221개이며, 기존 466개의 이름/성공 상태를 대조해 누락과 회귀 실패가 없었다. 기존 12개 개선 전 결함 대조군도 그대로 통과했다. 근거는 [시작 결과](../Logs/Task013/BaselineResults.json), [최종 결과](../Logs/Task013/FullFinalResults.json), [회귀 대조](../Logs/Task013/RegressionComparison.json)다.

이번 범위에서 새 Runtime 결함은 재현되지 않아 **Runtime 수정 없이** 통합 검증만 추가했다. 신규 파일은 [WorldProjectionIntegrationTests.cs](../Assets/_DimensionTraveler/Tests/PlayMode/WorldProjectionIntegrationTests.cs)와 `.meta`이며 문서는 이 파일과 GroundDetector.md를 갱신했다. 기존 테스트, PlayerMotor 수치, 접지 조건, 13개 샘플과 15%포인트 히스테리시스, 원본 지형, 씬/프리팹, 패키지/어셈블리 및 프로젝트 설정은 변경하지 않았다. 상세 로그는 Git에서 제외된 `Logs/Task013/`에 보관한다.

### 최종 구성과 다음 시스템의 호출 경계

```text
명시적 SupportSurfaceIdentity 목록
  → WorldProjectionGenerator.RefreshProjections
  → ProjectionMapping + 원본 Collider별 BoxCollider/ProjectionColliderLink
  → 개발용 플레이어 필터 + 생성기/플레이어 접촉 보정 등록
  → 실제 물리 접촉(확정된 내부 경계 법선만 보정)
  → GroundDetector의 실제 접촉 묶음 수집
  → 실제 접촉 후보의 13개 샘플과 기존 선택 규칙
  → GroundState.SupportSurface
      ├ 실제 접촉 투영 Collider
      └ 현재 매핑의 원본 Collider/ID/기준 깊이
```

ProjectionContactFilter의 스냅샷은 메인 스레드에서 현재 형상/소유권으로 준비한다. 물리 스레드에서 실행될 수 있는 ContactModifyEvent/CCD 경로는 숫자 스냅샷과 전달된 접촉 버퍼를 사용하며, Unity 객체 생성/파괴 또는 Transform 조회/수정을 하지 않는다. 확정된 동높이 내부 Z 경계의 법선만 바꾸고 물리 속도나 GroundState를 대입하지 않는다. GroundDetector의 ContactEvent 경로는 실제 접촉 묶음을 수집하는 별도 책임이다.

| 현재 API/설정 | 호출자에게 필요한 규약 |
| --- | --- |
| `SetSources`, `TrySetThickness`, `RefreshProjections` | 명시적 대상/두께를 정하고 Refresh로 반영. 원본 형상 변경을 매 프레임 자동 추적하지 않음 |
| `PruneInvalidSources` | 수동 물리에서는 `Prune → Motor.Simulate → PhysicsScene.Simulate` 순서 준수. 즉시 물리 쿼리가 필요하면 호출자가 Transform 동기화 경계 관리 |
| `Mapping.TryGetProjectionSources`, `TryGetSourceData`, `TryGetSourceDepth` | 생성기의 **현재 Mapping**을 조회. Refresh/Clear 이전 Mapping이나 SupportSurface를 확정 상태로 저장하지 않음 |
| `ProjectionColliderLink.TryGetContactSource` | 현재 소유 생성기/충돌 활성/단일 원본의 가용성을 확인한 접촉 정보 조회 |
| `GroundDetector.ConfigureGeometry` | 접촉/이전 발판/Probe 초기화 후 새 실제 접촉을 기다림. 위치/속도 또는 물리 충돌 필터를 변경하는 API는 아님 |
| `SupportSurface.Collider`, `SourceCollider`, `SourceIdentity`, `TryGetSourceDepth` | 실제 접촉 표현과 원본 메타데이터를 구분. 공중에서는 현재 State의 발판 없음 |
| `WorldProjectionGenerator.RegisterProjectionPlayer` | 현재 internal 등록 훅. 반환 토큰을 대칭적으로 해제. 기존 ProjectionPlayground가 개발용 설정/복원을 소유 |
| `PlayerMotor.MovementMode`, `MovementCamera` | 2D는 현재 X 고정 및 월드 Z 이동, 3D는 카메라 기준 X/Z 이동. X=0 정렬이나 원본 깊이 복원은 별도 정책 필요 |

생성/Refresh는 유효 원본의 기존 표현을 재사용한다. Clear/Remove/Prune은 매핑을 먼저 무효화하며 Play의 실제 객체 파괴는 프레임 끝까지 지연될 수 있다. 그 사이 과거 표현을 접지로 유지하지 않는다. 재생성한 새 Collider는 새 실제 접촉으로만 지지가 된다. 비활성 원본을 다시 활성화해도 자동 생성되지 않으므로 Refresh가 필요하다.

### 실제 검증한 시나리오

| 신규 통합 테스트 | 사례 수 | 확인한 내용 |
| --- | ---: | --- |
| `SixSurfaceRouteReversalsStopsAndRealGapKeepPhysicalAndLogicalState` | 2 | 다른 깊이의 연결 발판 6개, 두 번 왕복, 끝 정지와 경계 방향 전환, Discrete/ContinuousDynamic, 별도 7번째 발판 앞 3m 실제 구멍에서 낙하 |
| `SixSurfaceBoundaryJumpsLandOnNextOriginalWithoutHistoricalSupport` | 1 | 다섯 경계에서 즉시 해제 점프, 발사 직후 공중/발판 해제, 다음 원본 발판 착지와 ID/깊이 복구 |
| `MultipleBoxesOnOneIdentityKeepExplicitOffsetDepthAfterRegeneration` | 1 | 같은 Identity의 두 Box를 각각 접촉/매핑, 명시 기준점 깊이, Clear/재생성 후 과거 참조 무효화 |
| `ThreeCoincidentSourcesUseActualCandidatesAndReevaluateEveryRemovedWinner` | 2 | 3중 완전 중첩과 정방향/역방향 등록, 독립 접촉 관찰자와 실제 후보 대조, 선택 원본 순차 제거 후 재선택/최종 공중 |
| `RepeatedOriginalAndProjectedSetupsInvalidateContactsWithoutChangingVelocityOrGlobalMatrix` | 1 | 개발용 원본/투영 설정 3회 왕복, 설정 호출의 속도 보존, 이전 접촉 해제, 실제 접촉 표현 분리와 전역 행렬 비변경 |
| `RepeatedThicknessRefreshAndRecreationKeepActiveRegistrationAndBoundaryState` | 3 | 수동 물리 간격 0.01/0.02/약 0.0333333초, 각각 12회 두께 변경/갱신, 주기적 Clear/재생성, 실제 경계 왕복 |
| `ScaleGenerationRefreshCleanupAndSubscriptionsRemainBounded` | 1 | 10/50/100개별 10회 생성/제거와 매회 5회 Refresh, 실제 경계 이동, 바인딩/객체/구독 정리 및 메모리 관측 |

단순 State 내부 비교만으로 접촉을 입증하지 않는다. 독립 충돌 관찰자의 실제 접촉 Collider와 후보를 대조하고 실제 낙하와 원본/표현 수명도 검사했다. 테스트 임시 지형은 LocalPhysicsMode.Physics3D 씬에만 생성하고 TearDown에서 씬을 해제한다. 이벤트 구독 수는 매 테스트의 시작 기준으로 복귀해야 한다. 수동 시간 간격 변경은 테스트 호출 인수이며 프로젝트 Fixed Timestep을 변경하지 않았다.

원본/ID 누락 및 중복, 지원하지 않는 형상, 비활성화/파괴, 생성기 비활성화/파괴, 실제 벽/0.25m 단차/외곽, 다른 생성기/미등록 body 제외, CCD sweep, 기존 코요테/점프 버퍼/가변 점프는 기존 테스트의 재실행으로 함께 확인했다. 이 항목을 신규 테스트로 중복 계산하지 않는다.

### 매핑, 접지와 경계 관측

- 원본 X=-7.5에 로컬 깊이 기준점 X=+1.25를 둔 동일 Identity의 두 Box는 모두 **깊이 -6.25**로 조회됐다. 실제 접촉 투영 평면은 X=0이고 각 Box의 원본 Collider 참조는 달랐다. Clear 후 이전 SupportSurface/바인딩은 즉시 무효였고 재생성 후 새 Collider로 정상 접지했다.
- 6개 연결 발판의 왕복에서는 각 원본 ID를 모두 거쳤고 지지 상실 이벤트는 0회였다. 정상 평면의 중심 Y=1, vy=0을 각각 0.0001m/0.0001m/s 오차로 검사했다. 실제 구멍에서는 Y<0.5까지 낙하하고 IsGrounded=false/발판 없음이었다.
- 다섯 경계 점프의 발사 vy는 4.20214224m/s, 관측 상승량은 0.858456254m였다. 즉시 해제의 최소 점프 목표 0.9m와 유한 물리 간격의 적분 차이를 포함한 기존 동작이며, 최대 높이 점프나 경계 들뜸 값으로 해석하지 않는다. 착지 원본 깊이는 순서대로 6, -7, 8, -9, 10이었다. [점프 기록](../Logs/Task013/SixSurfaceJumps.csv)을 보관한다.
- 3중 완전 중첩에서는 두 등록 순서 모두 독립 관찰자와 세 실제 후보가 일치했고 동률 A 선택 후 A 제거→B, B 제거→C, C 제거→공중이었다. 13개 샘플과 기존 히스테리시스를 사용했다. 다른 PhysX/플랫폼에서 모든 중첩 Collider가 항상 접촉한다는 보장은 하지 않는다. [정방향](../Logs/Task013/TripleOverlap_False.csv), [역방향](../Logs/Task013/TripleOverlap_True.csv)이 근거다.
- 2D/3D 개발 설정 반복에서는 속도가 설정 호출 자체로 바뀌지 않았고 이전 접촉이 남지 않았다. 물리 실행 후 원본 모드에는 원본만, 투영 모드에는 투영 표현만 실제 접촉했다. 전역 32×32 충돌 행렬과 원본 Transform/Collider 작성값은 보존됐다. 이는 테스트 배치와 설정 전환 검증이며 실제 차원 전환 구현이 아니다.

### 실제 Editor Play와 콜백 수명

저장된 Prototype_Projection2D 씬에서 Domain Reload/Scene Reload의 네 조합을 각각 두 번, 총 **8회 Play 진입/종료**했다. 각 Play에서 실제 InputReader에 가상 게임패드를 매 입력 갱신 전 공급하고 자동 FixedUpdate/3D 물리로 A↔B↔C를 두 번 왕복했다. 총 16회 왕복/64회 경계 통과, 관측 2291개 물리 단계에서 모든 실행의 None=0, 중심 Y 최대=1, 지지 상실 이벤트=0이었다. 위치/속도 대입이나 수동 Physics.Simulate로 씬을 이동시키지 않았다. 이는 **Editor Play 자동 입력 검증이며 사람의 직접 조작 검증은 아니다.**

| Enter Play 설정값 | Domain Reload | Scene Reload | Play 횟수 |
| --- | --- | --- | ---: |
| 0, 옵션 비활성 | 켬 | 켬 | 2 |
| 1 | 끔 | 켬 | 2 |
| 2 | 켬 | 끔 | 2 |
| 3 | 끔 | 끔 | 2 |

각 활성 Play의 생성 Link는 3개, 프로젝트의 ContactEvent/ContactModifyEvent/ContactModifyEventCCD 구독은 각각 1개였다. 모든 종료에서 생성 Link와 세 구독은 각각 0, 중복/파괴된 대상 구독은 0이었다. 원본 지형 fingerprint도 8회 모두 같았다. [LifecycleSummary.json](../Logs/Task013/LifecycleSummary.json), `Lifecycle_mode*_playing/stopped.json`, `LiveFrames_mode*_playing.csv`에 상태/샘플/접촉/법선을 남겼다.

초기 계측에서 FindObjectsByType가 DontSave 생성 객체를 제외해 Link를 0개로 잘못 셌다. 이를 **로드된 씬 루트의 자식 탐색**으로 고쳐 8회를 다시 검증했다. 이는 진단 도구의 집계 오류이며 Runtime 결함/수정이 아니다. 실패 계측 기록도 `LifecycleInitialCounterFailure.json`에 보존했다.

시험 후 원래 Enter Play 옵션(enabled=true, DisableDomainReload), EditorSettings.asset의 바이트, autoTick=false와 runInBackground=false를 복원했다. 최종 Play stopped/sceneDirty=false, 생성 Link/세 프로젝트 구독/파괴된 대상은 모두 0이다. [최종 수명 상태](../Logs/Task013/Lifecycle_final.json), [Editor 상태](../Logs/Task013/EditorFinal.json)를 참고한다. 시작 이후 Console 오류/경고는 모두 0이고 compilationFailed=false였다. Console을 비우지 않았다. [최종 Console](../Logs/Task013/ConsoleFinal.json)을 보관한다.

### 성능과 반복 안정성 측정

측정 환경은 Windows 11(10.0.26200) 64bit, Ryzen 7 9800X3D(16스레드), RAM 31621MB, RTX 5070 Ti, Unity 6000.7.0f1/Unity Pipeline 1.1.0이다. Unity CLI 실제 실행 버전은 1.3.0이다. 기본 contactOffset 약 0.01m, solver iterations 6/velocity iterations 1이며, 성능 fixture는 수동 0.02초 물리 간격이다. [Environment.json](../Logs/Task013/Environment.json)에 원래 값을 기록했다.

별도 PhysicsScene의 정적 Box와 플레이어/접촉 보정 등록을 포함해 각 규모에서 **10회 생성/정리, 회당 5회 같은 형상 Refresh**를 측정했다. 렌더링 객체/빌드 실행/여러 플레이어의 부하 시험은 아니다. 아래는 최종 전체 477개 실행에서 나온 값이며 단위는 ms, Refresh 열은 **5회 합계**다.

| 원본/투영 수 | 생성 평균(최소~최대) | Refresh 5회 평균 | Clear 즉시 평균 | 다음 프레임 정리 확인까지 평균 |
| --- | ---: | ---: | ---: | ---: |
| 10 | 0.324(0.314~0.338) | 0.525 | 0.054 | 3.536 |
| 50 | 1.672(1.657~1.710) | 4.477 | 0.164 | 3.855 |
| 100 | 4.687(4.566~5.168) | 14.445 | 0.332 | 4.893 |

생성 시간에는 Refresh 호출과 성공 검사, 매핑/필터/스냅샷 준비가 포함된다. 생성 후 Transform 동기화와 이동은 시간 구간 밖이다. Clear 즉시 구간과 달리 다음 프레임 열은 Destroy 지연 및 Editor/테스트 스케줄링 대기를 포함하므로 순수 파괴 CPU 비용이 아니다. 각 회의 생성 Collider/바인딩 수는 정확히 N/N, Clear 직후 바인딩은 0, 다음 프레임의 캡처한 Collider/자식 객체/루트 잔존은 0이었다. Refresh는 기존 표현 참조를 재사용했고 종료 시 구독은 시작 기준으로 돌아왔다. 각 규모의 경계 이동 307단계와 정지 구간에서 잘못된 접지 해제 이벤트는 0이었다.

GC 수집 후 managed memory의 측정 시작→종료 차이는 순서대로 -32768/0/0바이트였다. 회별 Profiler.GetTotalAllocatedMemoryLong도 기록했으나 Editor 전체 할당량과 캐시/풀을 포함하며 이 시스템만의 native memory는 아니다. 이 유한 반복에서 객체/구독 잔존과 지속적인 managed 증가를 관측하지 않았다는 결론이며, 장시간/모든 플랫폼에서 누수가 없다는 보장은 아니다. [PerformanceFinalSummary.json](../Logs/Task013/PerformanceFinalSummary.json), [10개](../Logs/Task013/Scale_10.csv), [50개](../Logs/Task013/Scale_50.csv), [100개](../Logs/Task013/Scale_100.csv)를 보관한다. 수치는 Editor 측정이며 실제 빌드 성능으로 일반화하지 않는다. 형상 변경 시 이웃 준비 O(n²), 접촉 콜백의 배열 검색 및 Detector별 ContactEvent 헤더 순회 비용은 유지된다.

### 알려진 제약과 5-5 착수 조건

현재 정적/비회전 Box, 명시적 원본/생성기/플레이어, 같은 PhysicsScene의 범위에서 **5-4 구현 및 통합 검증 완료로 진행 가능**하다. 사람의 하드웨어 직접 조작, 실제 빌드/다른 플랫폼, 다양한 contactOffset/solver 설정, 모든 CCD 순서, 장시간/다중 플레이어 성능은 미검증이다. 수동 0.01/0.02/약 0.0333333초 검증을 모든 프로젝트 물리 설정의 보장으로 확대하지 않는다. 회전/동적/비정형 지형, 다른 생성기 사이의 연속 경계 보정은 지원하지 않는다.

5-5 Dimension Controller를 작성하기 전에 다음 정책과 호출 순서를 정해야 한다.

1. **전환 기준 원본:** 실제 현재 SupportSurface와 코요테 점프 기회/버퍼 요청을 분리한다. 공중 전환에서 원본 깊이를 무엇으로 선택할지는 미정이며 과거 발판 잔존으로 해결하지 않는다.
2. **깊이 배치와 공간 확보:** X=0과 원본 기준점의 월드 X를 구분하고 목표 위치의 겹침/벽을 검사한다. 같은 물리 단계의 X 배치+FreezePositionX가 이전 깊이에 고정될 수 있다는 Task 012-B 관측을 고려해 pose 확정/제약 적용 순서를 검증한다. 현재 Motor는 진입 당시 X만 고정한다.
3. **전환 중 상태:** 수평/수직 속도, 점프 유지/해제, 코요테 타이머와 점프 버퍼를 보존하거나 초기화할 정책을 명시한다. ConfigureGeometry의 접촉 초기화가 이 상태 전체를 관리하지는 않는다.
4. **단일 설정 주체와 물리 경계:** 이동 모드, 접지 모드, 플레이어/표현 필터, 접촉 보정 등록/해제와 현재 Mapping을 한 주체가 물리 단계에 맞춰 조율해야 한다. ContactEvent 처리 중간 관측을 완료 상태로 사용하지 않는다. 개발용 ProjectionPlayground를 실제 전환 Coordinator로 간주하지 않는다.
5. **월드 범위:** 전역 레이어 8을 공유하는 다른 생성기의 접촉은 논리 소유권 검사와 별개로 물리 마스크만으로 분리되지 않는다. 다중 생성기/정책 소유자 및 여러 플레이어를 지원하려면 범위와 수명 정책을 먼저 결정하고 검증한다.

실제 Dimension Controller, 2D↔3D 전환, 플레이어 깊이 정렬, 카메라 차원 전환 연출과 전체 Physics Coordinator는 아직 구현하지 않았다. 이 작업에서 API를 새로 공개하거나 해당 기능을 미리 추가하지 않았다.
