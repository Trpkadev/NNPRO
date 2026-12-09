using System.Security.Claims;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Models.DTOs.Request;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;

namespace Backend.UnitTests.Extensions;

public sealed class MvcAndRoutingExtensionsTests {
    #region JsonOrDictionaryModelBinder

    private static async Task<DefaultModelBindingContext> BindFiltersAsync(string? rawValue)
    {
        var valueProvider = Substitute.For<IValueProvider>();
        valueProvider.GetValue("Filters").Returns(rawValue is null ? ValueProviderResult.None : new ValueProviderResult(rawValue));

        var context = new DefaultModelBindingContext {
            FieldName = "Filters",
            ModelState = new ModelStateDictionary(),
            ValueProvider = valueProvider
        };

        var binder = new JsonOrDictionaryModelBinder();
        await binder.BindModelAsync(context);
        return context;
    }

    [Fact]
    public async Task JsonOrDictionaryModelBinder_BindsEmptyJsonAndKeyValuePairs()
    {
        var emptyCtx = await BindFiltersAsync(null);
        emptyCtx.Result.IsModelSet.ShouldBeTrue();
        ((Dictionary<string, string>)emptyCtx.Result.Model!).ShouldBeEmpty();

        var jsonCtx = await BindFiltersAsync("""{"Title":"C#","Role":"Admin"}""");
        jsonCtx.Result.IsModelSet.ShouldBeTrue();
        var jsonDict = (Dictionary<string, string>)jsonCtx.Result.Model!;
        jsonDict["title"].ShouldBe("C#");
        jsonDict["ROLE"].ShouldBe("Admin");

        var kvCtx = await BindFiltersAsync(@"title=C#\, .NET,formula=a=b");
        kvCtx.Result.IsModelSet.ShouldBeTrue();
        var kvDict = (Dictionary<string, string>)kvCtx.Result.Model!;
        kvDict["Title"].ShouldBe("C#, .NET");
        kvDict["formula"].ShouldBe("a=b");
    }

    [Theory]
    [InlineData("""{"Title":null}""")]
    [InlineData("""{"Title":123""")]
    [InlineData("invalidpairwithoutequals")]
    [InlineData("=value")]
    [InlineData("key=")]
    public async Task JsonOrDictionaryModelBinder_InvalidInputs_FailBindingWithModelError(string rawValue)
    {
        var ctx = await BindFiltersAsync(rawValue);

        ctx.Result.IsModelSet.ShouldBeFalse();
        ctx.ModelState.ContainsKey("Filters").ShouldBeTrue();
    }

    #endregion

    #region UintRouteConstraint

    [Theory]
    [InlineData("0", true)]
    [InlineData("42", true)]
    [InlineData("4294967295", true)]
    [InlineData("-1", false)]
    [InlineData("4294967296", false)]
    [InlineData("abc", false)]
    [InlineData(null, false)]
    public void UintRouteConstraint_MatchesOnlyValidUnsignedIntegers(object? value, bool expected)
    {
        var constraint = new UintRouteConstraint();
        var values = new RouteValueDictionary();
        if (value is not null)
            values["id"] = value;

        constraint.Match(null, null, "id", values, RouteDirection.IncomingRequest).ShouldBe(expected);
    }

    #endregion

    #region CurrentUser & ClaimsPrincipalExtensions

    [Fact]
    public void CurrentUser_ResolvesCachesAndRejectsMissingOrInvalidSubClaim()
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        var httpContext = new DefaultHttpContext {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "123")]))
        };
        accessor.HttpContext.Returns(httpContext);

        var currentUser = new CurrentUser(accessor);
        currentUser.Id.ShouldBe(123u);
        // Cached value persists even if HttpContext changes later
        accessor.HttpContext.Returns((HttpContext?)null);
        currentUser.Id.ShouldBe(123u);

        var missingAccessor = Substitute.For<IHttpContextAccessor>();
        missingAccessor.HttpContext.Returns((HttpContext?)null);
        Should.Throw<ServiceException>(() => _ = new CurrentUser(missingAccessor).Id)
            .StatusCode.ShouldBe(StatusCodes.Status401Unauthorized);

        var badPrincipal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "not-a-uint")]));
        Should.Throw<ServiceException>(() => badPrincipal.GetRequiredUserId())
            .StatusCode.ShouldBe(StatusCodes.Status401Unauthorized);
    }

    #endregion

    #region RequiresPagingAttribute

    [Fact]
    public void RequiresPagingAttribute_AllowsCompletePagingRejectsMissingAndThrowsWithoutQueryParam()
    {
        var attr = new RequiresPagingAttribute();

        // Valid paging -> Result stays null
        var validCtx = CreateExecutingContext(new Dictionary<string, object?> { ["query"] = new RequestQuery { Page = 1, PageSize = 10 } });
        attr.OnActionExecuting(validCtx);
        validCtx.Result.ShouldBeNull();

        // Missing both -> 400 ValidationProblemDetails with traceId and both errors
        var missingCtx = CreateExecutingContext(new Dictionary<string, object?> { ["query"] = new RequestQuery() });
        attr.OnActionExecuting(missingCtx);
        var badReq = missingCtx.Result.ShouldBeOfType<BadRequestObjectResult>();
        var details = badReq.Value.ShouldBeOfType<ValidationProblemDetails>();
        details.Status.ShouldBe(StatusCodes.Status400BadRequest);
        details.Errors.ShouldContainKey(nameof(RequestQuery.Page));
        details.Errors.ShouldContainKey(nameof(RequestQuery.PageSize));
        details.Extensions.ShouldContainKey("traceId");

        // Missing RequestQuery argument -> InvalidOperationException
        var noQueryCtx = CreateExecutingContext(new Dictionary<string, object?> { ["id"] = 1u });
        Should.Throw<InvalidOperationException>(() => attr.OnActionExecuting(noQueryCtx));
    }

    private static ActionExecutingContext CreateExecutingContext(IDictionary<string, object?> args)
    {
        var httpContext = new DefaultHttpContext { TraceIdentifier = "trace-123" };
        httpContext.Request.Path = "/api/test";
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        return new ActionExecutingContext(actionContext, [], args, controller: new object());
    }

    #endregion
}
