using System.Security.Claims;
using CDC.Common.Contracts;
using CDC.Graph;
using CDC.Web.Features.Account;
using CDC.Web.Infrastructure;
using CDC.Web.Models;
using CDC.Web.Pages.UserAdmin;
using CDC.Web.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;

namespace CDC.Web.Tests.Pages;

public class GlobalUsersModelTests
{
    private static readonly Guid CurrentUserId = Guid.NewGuid();

    private sealed class FakeGlobalUsersApiService : IGlobalUsersApiService
    {
        public IReadOnlyList<GlobalUserDto> Users { get; init; } = [];

        public GlobalUserLookupResult Lookup { get; init; } = new() { Outcome = GlobalUserLookupOutcome.InvalidFormat };

        public GlobalUserActionResult ActionResult { get; init; } = new() { Outcome = GlobalUserActionOutcome.Success };

        public bool Throw { get; init; }

        public bool ThrowOnActions { get; init; }

        public SaveGlobalUserRequest? AddedRequest { get; private set; }

        public string? LookedUpUserName { get; private set; }

        public string? LookedUpEmailAddress { get; private set; }

        public (Guid Id, SaveGlobalUserRequest Request)? Updated { get; private set; }

        public Guid? DeletedId { get; private set; }

        public (GlobalUserSortColumn Column, bool Descending)? RequestedSort { get; private set; }

        public Task<PagedResult<GlobalUserDto>> GetGlobalUsersAsync(
            int pageNumber, int pageSize, GlobalUserSortColumn sortColumn, bool sortDescending, CancellationToken cancellationToken = default)
        {
            RequestedSort = (sortColumn, sortDescending);

            return Throw
                ? Task.FromException<PagedResult<GlobalUserDto>>(new HttpRequestException("boom"))
                : Task.FromResult(new PagedResult<GlobalUserDto>
                {
                    Items = Users,
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                    TotalRecords = Users.Count
                });
        }

        public Task<IReadOnlyList<GlobalUserDto>> GetRoleHoldersAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<GlobalUserLookupResult> LookupAsync(string userName, string? emailAddress = null, CancellationToken cancellationToken = default)
        {
            LookedUpUserName = userName;
            LookedUpEmailAddress = emailAddress;

            return ThrowOnActions ? Task.FromException<GlobalUserLookupResult>(new HttpRequestException("boom")) : Task.FromResult(Lookup);
        }

        public Task<GlobalUserActionResult> AddAsync(SaveGlobalUserRequest request, CancellationToken cancellationToken = default)
        {
            AddedRequest = request;
            return ThrowOnActions ? Task.FromException<GlobalUserActionResult>(new HttpRequestException("boom")) : Task.FromResult(ActionResult);
        }

        public Task<GlobalUserActionResult> UpdateAsync(Guid id, SaveGlobalUserRequest request, CancellationToken cancellationToken = default)
        {
            Updated = (id, request);
            return ThrowOnActions ? Task.FromException<GlobalUserActionResult>(new HttpRequestException("boom")) : Task.FromResult(ActionResult);
        }

        public Task<GlobalUserActionResult> DeleteAsync(Guid id, byte[] lastUpdated, CancellationToken cancellationToken = default)
        {
            DeletedId = id;
            return ThrowOnActions ? Task.FromException<GlobalUserActionResult>(new HttpRequestException("boom")) : Task.FromResult(ActionResult);
        }
    }

    private static GlobalUsersModel CreatePageModel(FakeGlobalUsersApiService api, bool signedInAsCurrentUser = true, IGraphClient? graph = null)
    {
        var provider = new EmptyModelMetadataProvider();
        var httpContext = new DefaultHttpContext();

        if (signedInAsCurrentUser)
        {
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ExternalUserClaimTypes.InternalUserId, CurrentUserId.ToString())], "test"));
        }

        return new GlobalUsersModel(api, graph ?? new FakeGraphClient(), NullLogger<GlobalUsersModel>.Instance)
        {
            PageContext = new PageContext
            {
                HttpContext = httpContext,
                ViewData = new ViewDataDictionary(provider, new ModelStateDictionary())
            },
            TempData = new TempDataDictionary(httpContext, new FakeTempDataProvider()),
            MetadataProvider = provider
        };
    }

    [Fact]
    public void UrlBuilders_PassTheListStateToTheUrlHelper()
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService());
        var url = new StubUrlHelper();
        model.Url = url;
        model.PageNumber = 3;
        model.SortColumn = GlobalUserSortColumn.FullName;
        model.SortDirection = "Ascending";
        var userId = Guid.NewGuid();

        model.BuildPageUrl(2);
        Assert.Equal(2, url.LastValues!["PageNumber"]);

        model.BuildSortUrl(GlobalUserSortColumn.FullName);
        Assert.Equal("Descending", url.LastValues["SortDirection"]);

        model.BuildSortUrl(GlobalUserSortColumn.UserName);
        Assert.Equal("Ascending", url.LastValues["SortDirection"]);

        model.BuildEditUrl(userId);
        Assert.Equal(userId, url.LastValues["EditUserId"]);

        model.BuildCloseUrl();
        Assert.Equal(3, url.LastValues["PageNumber"]);
    }

    private sealed class StubUrlHelper : IUrlHelper
    {
        public ActionContext ActionContext { get; } = new() { RouteData = new Microsoft.AspNetCore.Routing.RouteData() };

        public Microsoft.AspNetCore.Routing.RouteValueDictionary? LastValues { get; private set; }

        public string? Action(Microsoft.AspNetCore.Mvc.Routing.UrlActionContext actionContext) => "/url";

        public string? Content(string? contentPath) => contentPath;

        public bool IsLocalUrl(string? url) => true;

        public string? Link(string? routeName, object? values) => "/url";

        public string? RouteUrl(Microsoft.AspNetCore.Mvc.Routing.UrlRouteContext routeContext)
        {
            LastValues = new Microsoft.AspNetCore.Routing.RouteValueDictionary(routeContext.Values);

            return "/url";
        }
    }

    private sealed class FakeTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();

        public void SaveTempData(HttpContext context, IDictionary<string, object> values)
        {
        }
    }

    private static GlobalUserDto User(Guid? id = null, GlobalUserRole role = GlobalUserRole.ProfileEditor) => new()
    {
        Id = id ?? Guid.NewGuid(),
        UserName = @"DEFRA\jsmith",
        FullName = "Jo Smith",
        Organisation = "APHA",
        Role = role,
        LastUpdated = [1, 2, 3, 4, 5, 6, 7, 8]
    };

    [Fact]
    public async Task OnGet_LoadsUsers()
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService { Users = [User(), User()] });

        await model.OnGetAsync(CancellationToken.None);

        Assert.Equal(2, model.Users.Count);
        Assert.False(model.HasLoadError);
    }

    [Fact]
    public async Task OnGet_SortsByFullNameAscending_ByDefault()
    {
        var api = new FakeGlobalUsersApiService();
        var model = CreatePageModel(api);

        await model.OnGetAsync(CancellationToken.None);

        Assert.Equal((GlobalUserSortColumn.FullName, false), api.RequestedSort);
        Assert.Equal("ascending", model.GetAriaSort(GlobalUserSortColumn.FullName));
        Assert.Equal("none", model.GetAriaSort(GlobalUserSortColumn.UserName));
    }

    [Fact]
    public async Task OnGet_PassesTheRequestedSortToTheApi()
    {
        var api = new FakeGlobalUsersApiService();
        var model = CreatePageModel(api);
        model.SortColumn = GlobalUserSortColumn.Organisation;
        model.SortDirection = "Descending";

        await model.OnGetAsync(CancellationToken.None);

        Assert.Equal((GlobalUserSortColumn.Organisation, true), api.RequestedSort);
        Assert.Equal("descending", model.GetAriaSort(GlobalUserSortColumn.Organisation));
    }

    [Fact]
    public async Task OnPostLookupUser_ShowsEditHeading_ForAnExistingUser()
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService
        {
            Lookup = new GlobalUserLookupResult { Outcome = GlobalUserLookupOutcome.ExistingUser, Id = Guid.NewGuid(), UserName = @"DEFRA\jsmith" }
        });
        model.UserName = @"DEFRA\jsmith";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.True(model.IsNewUser);
        Assert.True(model.IsExistingUser);
        Assert.Equal("Edit profile editor", model.PanelHeading);
    }

    [Fact]
    public async Task OnPostLookupUser_ShowsAddHeading_ForANewUser()
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService
        {
            Lookup = new GlobalUserLookupResult { Outcome = GlobalUserLookupOutcome.NewUser, Id = Guid.NewGuid(), UserName = @"DEFRA\newuser" }
        });
        model.UserName = @"DEFRA\newuser";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.False(model.IsExistingUser);
        Assert.Equal("Add global user", model.PanelHeading);
    }

    [Fact]
    public async Task OnPostLookupUser_PrefillsTheName_FromTheDirectory()
    {
        var graph = new FakeGraphClient();
        var model = CreatePageModel(NewUserApi(), graph: graph);
        model.UserName = @"DEFRA\newuser";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.Equal("newuser", graph.RequestedSamAccountName);
        Assert.Equal("New User", model.FullName);
        Assert.True(model.ShowForm);
    }

    [Fact]
    public async Task OnPostLookupUser_TruncatesTheDirectoryName()
    {
        var model = CreatePageModel(NewUserApi(), graph: new FakeGraphClient { User = new GraphUser("id-1", null, null, new string('n', 150), null) });
        model.UserName = @"DEFRA\newuser";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.Equal(100, model.FullName.Length);
    }

    [Fact]
    public async Task OnPostLookupUser_ShowsNotInProfilesSystemError_WhenTheDirectoryHasNoMatch()
    {
        var model = CreatePageModel(NewUserApi(), graph: new FakeGraphClient { User = null });
        model.UserName = @"DEFRA\newuser";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.True(model.ShowLookup);
        Assert.Equal("The user is not currently in the profiles system.", model.FieldErrors["UserName"]);
    }

    [Fact]
    public async Task OnPostLookupUser_StillOpensTheForm_WhenTheDirectoryLookupFails()
    {
        var model = CreatePageModel(NewUserApi(), graph: new FakeGraphClient { Throw = true });
        model.UserName = @"DEFRA\newuser";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.True(model.ShowForm);
        Assert.Empty(model.FullName);
    }

    private static FakeGlobalUsersApiService NewUserApi() => new()
    {
        Lookup = new GlobalUserLookupResult { Outcome = GlobalUserLookupOutcome.NewUser, Id = Guid.NewGuid(), UserName = @"DEFRA\newuser" }
    };

    [Fact]
    public async Task OnPostLookupUser_SendsTheDirectoryEmailAddressToTheApi()
    {
        var api = NewUserApi();
        var model = CreatePageModel(api, graph: new FakeGraphClient { User = new GraphUser("id-1", "newuser", "  new.user@example.test ", "New", "User") });
        model.UserName = @"DEFRA\newuser";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.Equal(@"DEFRA\newuser", api.LookedUpUserName);
        Assert.Equal("new.user@example.test", api.LookedUpEmailAddress);
    }

    [Fact]
    public async Task OnPostLookupUser_OpensTheUserRecordThatHoldsTheEmailAddress_AsAnExistingUser()
    {
        var holderId = Guid.NewGuid();
        byte[] rowVersion = [9, 9, 9, 9, 9, 9, 9, 9];
        var api = new FakeGlobalUsersApiService
        {
            Lookup = new GlobalUserLookupResult
            {
                Outcome = GlobalUserLookupOutcome.ExistingUser,
                Id = holderId,
                UserName = @"DEFRA\newuser",
                FullName = "Jo Smith",
                Organisation = "APHA",
                Role = GlobalUserRole.PolicyProfileUser,
                SubscribedToReviewEmails = true,
                LastUpdated = rowVersion
            }
        };
        var model = CreatePageModel(api);
        model.UserName = @"DEFRA\newuser";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.True(model.ShowForm);
        Assert.True(model.IsExistingUser);
        Assert.Equal("Edit profile editor", model.PanelHeading);
        Assert.Equal(holderId, model.UserId);
        Assert.Equal(@"DEFRA\newuser", model.UserName);
        Assert.Equal("Jo Smith", model.FullName);
        Assert.Equal("APHA", model.Organisation);
        Assert.Equal(GlobalUserRole.PolicyProfileUser, model.Role);
        Assert.True(model.SubscribedToReviewEmails);
        Assert.Equal(rowVersion, model.LastUpdated);
    }

    [Fact]
    public async Task OnPostLookupUser_LooksTheUsernameUpWithoutAnEmailAddress_WhenTheDirectoryLookupFails()
    {
        var api = NewUserApi();
        var model = CreatePageModel(api, graph: new FakeGraphClient { Throw = true });
        model.UserName = @"DEFRA\newuser";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.Equal(@"DEFRA\newuser", api.LookedUpUserName);
        Assert.Null(api.LookedUpEmailAddress);
        Assert.True(model.ShowForm);
    }

    [Fact]
    public async Task OnPostLookupUser_StillOpensAnExistingUser_WhenTheDirectoryHoldsNoMatch()
    {
        var api = new FakeGlobalUsersApiService
        {
            Lookup = new GlobalUserLookupResult { Outcome = GlobalUserLookupOutcome.ExistingUser, Id = Guid.NewGuid(), UserName = @"DEFRA\jsmith" }
        };
        var model = CreatePageModel(api, graph: new FakeGraphClient { User = null });
        model.UserName = @"DEFRA\jsmith";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.True(model.ShowForm);
        Assert.Empty(model.FieldErrors);
        Assert.Null(api.LookedUpEmailAddress);
    }

    [Fact]
    public async Task OnPostLookupUser_SendsNoEmailAddress_WhenTheDirectoryHoldsNone()
    {
        var api = NewUserApi();
        var model = CreatePageModel(api, graph: new FakeGraphClient { User = new GraphUser("id-1", "newuser", null, "New", "User") });
        model.UserName = @"DEFRA\newuser";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.Null(api.LookedUpEmailAddress);
        Assert.Equal("New User", model.FullName);
    }

    [Fact]
    public async Task OnPostLookupUser_QueriesNeitherTheDirectoryNorTheApi_WhenTheUsernameIsBlank()
    {
        var api = NewUserApi();
        var graph = new FakeGraphClient();
        var model = CreatePageModel(api, graph: graph);
        model.UserName = "  ";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.Null(graph.RequestedSamAccountName);
        Assert.Null(api.LookedUpUserName);
    }

    [Fact]
    public async Task OnGet_SetsLoadError_WhenApiFails()
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService { Throw = true });

        await model.OnGetAsync(CancellationToken.None);

        Assert.True(model.HasLoadError);
        Assert.Empty(model.Users);
    }

    [Fact]
    public async Task OnGet_OpensEditForm_WithUserDetails()
    {
        var user = User(role: GlobalUserRole.PolicyProfileUser);
        var model = CreatePageModel(new FakeGlobalUsersApiService { Users = [user] });
        model.EditUserId = user.Id;

        await model.OnGetAsync(CancellationToken.None);

        Assert.True(model.ShowForm);
        Assert.False(model.IsNewUser);
        Assert.Equal(user.FullName, model.FullName);
        Assert.Equal(GlobalUserRole.PolicyProfileUser, model.Role);
    }

    [Fact]
    public async Task OnGet_OpensLookup_WhenAdding()
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService());
        model.AddUser = true;

        await model.OnGetAsync(CancellationToken.None);

        Assert.True(model.ShowLookup);
        Assert.False(model.ShowForm);
    }

    [Fact]
    public async Task Lookup_RequiresUsername()
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService());
        model.UserName = "  ";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.True(model.ShowLookup);
        Assert.True(model.FieldErrors.ContainsKey("UserName"));
    }

    [Theory]
    [InlineData(GlobalUserLookupOutcome.Blocked)]
    [InlineData(GlobalUserLookupOutcome.SsoUser)]
    [InlineData(GlobalUserLookupOutcome.InvalidFormat)]
    public async Task Lookup_ShowsError_ForRejectedOutcomes(GlobalUserLookupOutcome outcome)
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService { Lookup = new GlobalUserLookupResult { Outcome = outcome } });
        model.UserName = @"DEFRA\x";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.True(model.ShowLookup);
        Assert.False(model.ShowForm);
        Assert.True(model.FieldErrors.ContainsKey("UserName"));
    }

    [Fact]
    public async Task Lookup_OpensForm_ForExistingUser()
    {
        var id = Guid.NewGuid();
        var model = CreatePageModel(new FakeGlobalUsersApiService
        {
            Lookup = new GlobalUserLookupResult
            {
                Outcome = GlobalUserLookupOutcome.ExistingUser,
                Id = id,
                UserName = @"DEFRA\jsmith",
                FullName = "Jo Smith",
                Organisation = "APHA"
            }
        });
        model.UserName = @"DEFRA\jsmith";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.True(model.ShowForm);
        Assert.True(model.IsNewUser);
        Assert.Equal(id, model.UserId);
    }

    [Fact]
    public async Task Lookup_ShowsNotInProfilesSystemError_WhenUserNotFound()
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService
        {
            Lookup = new GlobalUserLookupResult { Outcome = GlobalUserLookupOutcome.NotFound }
        });
        model.UserName = @"DEFRA\new";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.False(model.ShowForm);
        Assert.Equal("The user is not currently in the profiles system.", model.FieldErrors["UserName"]);
    }

    [Fact]
    public async Task Save_Add_CallsAddAndRedirects()
    {
        var api = new FakeGlobalUsersApiService();
        var model = CreatePageModel(api);
        model.IsNewUser = true;
        model.UserId = Guid.NewGuid();
        model.UserName = @"DEFRA\jsmith";
        model.FullName = " Jo Smith ";
        model.Organisation = "APHA";
        model.Role = GlobalUserRole.ProfileEditor;

        var result = await model.OnPostSaveAsync(CancellationToken.None);

        Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal("Jo Smith", api.AddedRequest!.FullName);
        Assert.NotNull(model.SuccessMessage);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Save_Edit_SendsReviewEmailSubscription(bool subscribe)
    {
        var api = new FakeGlobalUsersApiService();
        var model = CreatePageModel(api);
        model.UserId = Guid.NewGuid();
        model.UserName = @"DEFRA\jsmith";
        model.FullName = "Jo Smith";
        model.Organisation = "APHA";
        model.Role = GlobalUserRole.ProfileEditor;
        model.SubscribedToReviewEmails = subscribe;

        await model.OnPostSaveAsync(CancellationToken.None);

        Assert.Equal(subscribe, api.Updated!.Value.Request.SubscribedToReviewEmails);
    }

    [Fact]
    public async Task Save_Add_SendsTheDirectoryEmailAndObjectId_ReadFromGraphAtSaveTime()
    {
        var objectId = Guid.NewGuid();
        var api = new FakeGlobalUsersApiService();
        var graph = new FakeGraphClient { User = new GraphUser(objectId.ToString(), "jsmith", " jo.smith@example.test ", "Jo", "Smith") };
        var model = CreatePageModel(api, graph: graph);
        model.IsNewUser = true;
        model.UserId = Guid.NewGuid();
        model.UserName = @"DEFRA\jsmith";
        model.FullName = "Jo Smith";
        model.Organisation = "APHA";
        model.Role = GlobalUserRole.ProfileEditor;

        await model.OnPostSaveAsync(CancellationToken.None);

        Assert.Equal("jsmith", graph.RequestedSamAccountName);
        Assert.Equal("jo.smith@example.test", api.AddedRequest!.EmailAddress);
        Assert.Equal(objectId, api.AddedRequest.SsoUserIdInt);
    }

    private const string NoEmailMessage = "The directory holds no email address for this user, so your changes were not saved.";
    private const string NoObjectIdMessage = "The directory returned no usable object id for this user, so your changes were not saved.";
    private const string NotFoundInDirectoryMessage = "This user was not found in the directory, so your changes were not saved.";
    private const string DirectoryUnavailableMessage = "We could not read this user's details from the directory, so your changes were not saved. Try again later.";
    private const string ValidObjectId = "7f0e1a2b-3c4d-4e5f-8a9b-0c1d2e3f4a5b";

    private static GlobalUsersModel CreateFilledForm(FakeGlobalUsersApiService api, IGraphClient graph, bool isNewUser)
    {
        var model = CreatePageModel(api, graph: graph);
        model.IsNewUser = isNewUser;
        model.UserId = Guid.NewGuid();
        model.UserName = @"DEFRA\jsmith";
        model.FullName = "Jo Smith";
        model.Organisation = "APHA";
        model.Role = GlobalUserRole.ProfileEditor;

        return model;
    }

    [Theory]
    [InlineData(null, ValidObjectId, NoEmailMessage)]
    [InlineData("  ", ValidObjectId, NoEmailMessage)]
    [InlineData("jo.smith@example.test", "not-a-guid", NoObjectIdMessage)]
    [InlineData("jo.smith@example.test", "00000000-0000-0000-0000-000000000000", NoObjectIdMessage)]
    public async Task Save_IsRefused_WhenTheDirectoryHoldsNoUsableEmailOrObjectId(string? mail, string id, string expectedMessage)
    {
        var api = new FakeGlobalUsersApiService();
        var graph = new FakeGraphClient { User = new GraphUser(id, "jsmith", mail, "Jo", "Smith") };
        var model = CreateFilledForm(api, graph, isNewUser: true);

        var result = await model.OnPostSaveAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Null(api.AddedRequest);
        Assert.Equal(expectedMessage, Assert.Single(model.GeneralErrors));
        Assert.True(model.ShowForm);
    }

    [Theory]
    [InlineData(false, true, NotFoundInDirectoryMessage)]
    [InlineData(true, true, DirectoryUnavailableMessage)]
    [InlineData(false, false, NotFoundInDirectoryMessage)]
    [InlineData(true, false, DirectoryUnavailableMessage)]
    public async Task Save_IsRefused_WhenTheDirectoryHasNoMatchOrIsUnavailable(bool graphThrows, bool isNewUser, string expectedMessage)
    {
        var api = new FakeGlobalUsersApiService();
        var model = CreateFilledForm(api, new FakeGraphClient { User = null, Throw = graphThrows }, isNewUser);

        var result = await model.OnPostSaveAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Null(api.AddedRequest);
        Assert.Null(api.Updated);
        Assert.Equal(expectedMessage, Assert.Single(model.GeneralErrors));
        Assert.True(model.ShowForm);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(@"DEFRA\")]
    public async Task Save_IsRefused_WithoutQueryingTheDirectory_WhenTheUsernameIsBlank(string? userName)
    {
        var api = new FakeGlobalUsersApiService();
        var graph = new FakeGraphClient();
        var model = CreateFilledForm(api, graph, isNewUser: false);
        model.UserName = userName!;

        var result = await model.OnPostSaveAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Null(graph.RequestedSamAccountName);
        Assert.Null(api.Updated);
        Assert.Equal(NotFoundInDirectoryMessage, Assert.Single(model.GeneralErrors));
    }

    [Fact]
    public async Task Save_Edit_SendsTheDirectoryEmailAndObjectId_ReadFromGraphAtSaveTime()
    {
        var objectId = Guid.NewGuid();
        var api = new FakeGlobalUsersApiService();
        var graph = new FakeGraphClient { User = new GraphUser(objectId.ToString(), "jsmith", " jo.smith@example.test ", "Jo", "Smith") };
        var model = CreateFilledForm(api, graph, isNewUser: false);

        var result = await model.OnPostSaveAsync(CancellationToken.None);

        Assert.IsType<RedirectToPageResult>(result);
        Assert.Equal("jsmith", graph.RequestedSamAccountName);
        Assert.Equal("jo.smith@example.test", api.Updated!.Value.Request.EmailAddress);
        Assert.Equal(objectId, api.Updated.Value.Request.SsoUserIdInt);
    }

    [Fact]
    public async Task Save_ShowsTheApiMessage_WhenTheEmailOrDirectoryAccountBelongsToAnotherUser()
    {
        const string message = "The directory account is already linked to another user.";
        var api = new FakeGlobalUsersApiService
        {
            ActionResult = new GlobalUserActionResult { Outcome = GlobalUserActionOutcome.ValidationFailed, ErrorMessage = message }
        };
        var model = CreateFilledForm(api, new FakeGraphClient(), isNewUser: false);

        var result = await model.OnPostSaveAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Equal(message, Assert.Single(model.GeneralErrors));
        Assert.Null(model.SuccessMessage);
    }

    [Fact]
    public async Task Save_Edit_CallsUpdate()
    {
        var api = new FakeGlobalUsersApiService();
        var model = CreatePageModel(api);
        model.UserId = Guid.NewGuid();
        model.UserName = @"DEFRA\jsmith";
        model.FullName = "Jo Smith";
        model.Organisation = "APHA";
        model.Role = GlobalUserRole.PolicyProfileUser;

        await model.OnPostSaveAsync(CancellationToken.None);

        Assert.Equal(model.UserId, api.Updated!.Value.Id);
        Assert.Equal(GlobalUserRole.PolicyProfileUser, api.Updated.Value.Request.Role);
    }

    [Fact]
    public async Task Save_ShowsFieldErrors_AndSkipsApi_WhenInvalid()
    {
        var api = new FakeGlobalUsersApiService();
        var model = CreatePageModel(api);
        model.UserId = Guid.NewGuid();

        var result = await model.OnPostSaveAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.True(model.FieldErrors.ContainsKey("Role"));
        Assert.True(model.FieldErrors.ContainsKey("FullName"));
        Assert.True(model.FieldErrors.ContainsKey("Organisation"));
        Assert.Null(api.Updated);
    }

    [Fact]
    public async Task Save_BlocksRemovingOwnProfileEditorRights()
    {
        var api = new FakeGlobalUsersApiService();
        var model = CreatePageModel(api);
        model.UserId = CurrentUserId;
        model.FullName = "Me";
        model.Organisation = "APHA";
        model.Role = GlobalUserRole.PolicyProfileUser;

        await model.OnPostSaveAsync(CancellationToken.None);

        Assert.True(model.FieldErrors.ContainsKey("Role"));
        Assert.Null(api.Updated);
    }

    [Fact]
    public async Task Save_ShowsApiError_WhenApiRejects()
    {
        var api = new FakeGlobalUsersApiService
        {
            ActionResult = new GlobalUserActionResult { Outcome = GlobalUserActionOutcome.Conflict, ErrorMessage = "Changed." }
        };
        var model = CreatePageModel(api);
        model.UserId = Guid.NewGuid();
        model.UserName = @"DEFRA\jsmith";
        model.FullName = "Jo";
        model.Organisation = "APHA";
        model.Role = GlobalUserRole.ProfileEditor;

        var result = await model.OnPostSaveAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains("Changed.", model.GeneralErrors);
        Assert.True(model.ShowForm);
    }

    [Fact]
    public async Task Delete_CallsApiAndReportsSuccess()
    {
        var api = new FakeGlobalUsersApiService();
        var model = CreatePageModel(api);
        model.UserId = Guid.NewGuid();

        await model.OnPostDeleteAsync(CancellationToken.None);

        Assert.Equal(model.UserId, api.DeletedId);
        Assert.NotNull(model.SuccessMessage);
    }

    [Fact]
    public async Task Delete_RefusesToDeleteSelf()
    {
        var api = new FakeGlobalUsersApiService();
        var model = CreatePageModel(api);
        model.UserId = CurrentUserId;

        await model.OnPostDeleteAsync(CancellationToken.None);

        Assert.Null(api.DeletedId);
        Assert.NotNull(model.DeleteErrorMessage);
    }

    [Fact]
    public async Task Delete_ReportsApiFailure()
    {
        var api = new FakeGlobalUsersApiService
        {
            ActionResult = new GlobalUserActionResult { Outcome = GlobalUserActionOutcome.Conflict, ErrorMessage = "Changed." }
        };
        var model = CreatePageModel(api);
        model.UserId = Guid.NewGuid();

        await model.OnPostDeleteAsync(CancellationToken.None);

        Assert.Equal("Changed.", model.DeleteErrorMessage);
        Assert.Null(model.SuccessMessage);
    }

    [Fact]
    public async Task Delete_ReportsError_WhenApiThrows()
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService { ThrowOnActions = true });
        model.UserId = Guid.NewGuid();

        await model.OnPostDeleteAsync(CancellationToken.None);

        Assert.Equal("We could not delete this global user. Try again later.", model.DeleteErrorMessage);
    }

    [Fact]
    public async Task Lookup_ShowsGeneralError_WhenApiThrows()
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService { ThrowOnActions = true });
        model.UserName = @"DEFRA\x";

        await model.OnPostLookupUserAsync(CancellationToken.None);

        Assert.Single(model.GeneralErrors);
        Assert.False(model.ShowForm);
    }

    [Fact]
    public async Task Save_ShowsGeneralError_WhenApiThrows()
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService { ThrowOnActions = true });
        model.UserId = Guid.NewGuid();
        model.UserName = @"DEFRA\jsmith";
        model.FullName = "Jo";
        model.Organisation = "APHA";
        model.Role = GlobalUserRole.ProfileEditor;

        var result = await model.OnPostSaveAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains("We could not save your changes. Try again later.", model.GeneralErrors);
    }

    [Fact]
    public async Task Save_RejectsOverlongNames()
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService());
        model.UserId = Guid.NewGuid();
        model.FullName = new string('a', 101);
        model.Organisation = new string('b', 101);
        model.Role = GlobalUserRole.ProfileEditor;

        await model.OnPostSaveAsync(CancellationToken.None);

        Assert.True(model.FieldErrors.ContainsKey("FullName"));
        Assert.True(model.FieldErrors.ContainsKey("Organisation"));
    }

    [Theory]
    [InlineData("All")]
    [InlineData("20")]
    [InlineData("junk")]
    public async Task OnGet_AcceptsAnyPageSizeSelection(string pageSize)
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService { Users = [User()] });
        model.PageSize = pageSize;

        await model.OnGetAsync(CancellationToken.None);

        Assert.Single(model.Users);
    }

    [Fact]
    public void IsCurrentUser_IsFalse_WhenNotSignedIn()
    {
        var model = CreatePageModel(new FakeGlobalUsersApiService(), signedInAsCurrentUser: false);

        Assert.False(model.IsCurrentUser(CurrentUserId));
    }
}
