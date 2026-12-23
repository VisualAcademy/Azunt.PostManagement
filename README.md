# Azunt.PostManagement 1.1.0

SQL Server의 게시글을 EF Core, Dapper, ADO.NET으로 관리합니다. 라이브러리는 .NET 8, 10, 11을 지원하며 Azunt.Web 예제는 .NET 11을 사용합니다.

## Azunt.Web에서 구현 선택하기

서버 프로젝트의 기존 `appsettings.Development.json`에 다음 섹션을 추가하고 앱을 다시 시작합니다. 예제는 Dapper와 로컬 파일 저장소를 사용합니다. 기존 `Logging`과 `ConnectionStrings` 항목은 유지합니다.

```json
{
  "PostManagement": {
    "Repository": "Dapper",
    "Storage": "Local"
  }
}
```

| 설정 | 선택 가능한 키 | 생략 시 기본값 |
| --- | --- | --- |
| `PostManagement:Repository` | `EfCore`, `Dapper`, `AdoNet` | `EfCore` |
| `PostManagement:Storage` | `AzureBlob`, `Local` | `AzureBlob` |

키는 대소문자를 구분합니다. 환경 변수로는 `PostManagement__Repository`와 `PostManagement__Storage`를 사용합니다. 잘못된 키를 지정하면 앱이 시작될 때 오류를 표시합니다.

세 구현은 모두 `ConnectionStrings:DefaultConnection`을 사용합니다. 로컬 파일 모드도 게시글을 저장할 SQL Server가 필요합니다. Azure Blob을 쓰려면 서버의 `AzureBlobStorage:Default:ConnectionString`과 `ContainerName`을 실제 값으로 설정합니다. 연결 문자열은 사용자 비밀 또는 배포 환경에 보관합니다.

첨부파일은 Azure 컨테이너의 `posts/` 또는 서버 콘텐츠 루트의 `App_Data/posts/`에 저장합니다. 로컬 폴더에는 쓰기 권한과 영구 저장 공간이 필요합니다. DB에는 파일명만 저장하므로 **저장소를 바꾸기 전에 기존 파일을 같은 이름으로 옮겨야 합니다.** 자동 이전이나 다른 저장소로의 재시도는 수행하지 않습니다.

## 키 기반 DI 사용하기

```csharp
using Azunt.PostManagement;

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("DefaultConnection is missing.");

builder.Services.AddKeyedPostRepositories(connectionString, PostRepositoryKeys.Dapper);
```

이 경우 키 없는 `IPostRepository`와 `PostRepositoryKeys.Default`는 같은 범위에서 동일한 Dapper 인스턴스를 반환합니다. 특정 구현을 직접 지정할 수도 있습니다.

```csharp
// MVC 액션에서 EF Core를 직접 선택하는 예
public async Task<IActionResult> Index(
    [FromKeyedServices(PostRepositoryKeys.EfCore)] IPostRepository repository)
{
    return View(await repository.GetAllAsync());
}
```

```csharp
// Blazor 컴포넌트에서 앱의 기본 구현 사용
[Inject(Key = PostRepositoryKeys.Default)]
private IPostRepository Repository { get; set; } = null!;
```

단일 구현만 필요한 기존 프로젝트는 `AddDependencyInjectionContainerForPostApp(connectionString)`을 계속 사용할 수 있습니다. 이 메서드는 기존 Transient 수명을 유지합니다. 같은 앱에서 두 등록 메서드를 중복 호출하지 않습니다.

## 1.1.0 변경 사항

- 세 구현에서 제목, 첨부파일 정보, 부모 ID와 키, 표시 순서를 조회합니다. 새 글에는 마지막 표시 순서를 할당합니다.
- 페이징 조회에서 양수인 `int`·`long`은 `ParentId`, 비어 있지 않은 문자열은 `ParentKey`로 필터링합니다. 전체 조회는 숫자 0이나 빈 문자열을 전달합니다. `searchField`가 `Title`이면 제목, 그 외에는 이름을 검색합니다.
- 편집 시 작성 정보와 표시 순서를 보존합니다. 삭제된 행은 수정되지 않습니다. 순서 변경은 `MoveUpAsync`와 `MoveDownAsync`를 사용합니다.
- 게시판에서 첨부파일은 저장 버튼을 누를 때 업로드합니다. 파일을 교체할 때는 DB에 반영한 후 이전 파일을 삭제합니다. 파일 저장과 DB 갱신은 별개이므로 DB 오류나 정리 실패 시 남은 파일을 확인합니다.
- Azunt.Web의 목록과 편집, 콤보 상자, Excel 내보내기, 첨부파일 다운로드에서 동일한 설정을 사용합니다.

## 개발 및 확인

저장소 루트에서 .NET 11 SDK로 실행합니다.

```sh
dotnet build src/Azunt.PostManagement/Azunt.Web/Azunt.Web -c Release
dotnet run --project tests/Azunt.PostManagement.Smoke -c Release
dotnet pack src/Azunt.PostManagement/Azunt.PostManagement -c Release
```

스모크 테스트는 실제 DB와 Azure에 접속하지 않습니다. SQL Server 연동은 별도 테스트 DB에서 `/Posts`와 `/Posts/PostList/News`로 확인합니다. 한 구현으로 글과 첨부파일을 등록한 뒤 다른 구현으로 전환해 목록, 편집, 순서 변경, Excel 내보내기, 다운로드 및 삭제를 확인합니다.
