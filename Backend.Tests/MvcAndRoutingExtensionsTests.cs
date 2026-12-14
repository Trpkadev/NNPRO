using System.Globalization;
using System.Security.Claims;
using Backend.Configuration;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Models.DTOs.Request;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Backend.Tests;

public class MvcAndRoutingExtensionsTests {
    private static readonly IOptions<ApiLimitsOptions> DefaultApiLimits = Options.Create(new ApiLimitsOptions {
        MaxJsonRequestBodyBytes = 2 * 1024 * 1024,
        MaxFilterCount = 10,
        MaxFilterKeyLength = 64,
        MaxFilterValueLength = 128
    });

    private async static Task<DefaultModelBindingContext> BindFilters(string? rawValue)
    {
        var context = new DefaultModelBindingContext {
            FieldName = "Filters",
            ModelState = new ModelStateDictionary(),
            ValueProvider = new SimpleValueProvider("Filters", rawValue)
        };
        await new JsonOrDictionaryModelBinder(DefaultApiLimits).BindModelAsync(context);
        return context;
    }

    [Fact]
    public async Task Filter_binder_accepts_json_and_key_value_pairs()
    {
        var empty = await BindFilters(null);
        Assert.True(empty.Result.IsModelSet);
        Assert.Empty((Dictionary<string, string>)empty.Result.Model!);

        var json = await BindFilters("""{"Title":"C#","Role":"Admin"}""");
        Assert.True(json.Result.IsModelSet);
        var jsonDict = (Dictionary<string, string>)json.Result.Model!;
        Assert.Equal("C#", jsonDict["title"]);
        Assert.Equal("Admin", jsonDict["ROLE"]);

        var kv = await BindFilters(@"title=C#\, .NET,formula=a=b");
        Assert.True(kv.Result.IsModelSet);
        var kvDict = (Dictionary<string, string>)kv.Result.Model!;
        Assert.Equal("C#, .NET", kvDict["Title"]);
        Assert.Equal("a=b", kvDict["formula"]);
    }

    [Theory]
    [InlineData("""{"Title":null}""")]
    [InlineData("""{"Title":123""")]
    [InlineData("invalidpairwithoutequals")]
    [InlineData("=value")]
    [InlineData("key=")]
    public async Task Filter_binder_rejects_bad_input(string rawValue)
    {
        var ctx = await BindFilters(rawValue);
        Assert.False(ctx.Result.IsModelSet);
        Assert.True(ctx.ModelState.ContainsKey("Filters"));
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("42", true)]
    [InlineData("4294967295", true)]
    [InlineData("-1", false)]
    [InlineData("4294967296", false)]
    [InlineData("abc", false)]
    [InlineData(null, false)]
    public void UintRouteConstraint_only_unsigned_ints(object? value, bool expected)
    {
        var values = new RouteValueDictionary();
        if (value is not null)
            values["id"] = value;

        Assert.Equal(expected, new UintRouteConstraint().Match(null, null, "id", values, RouteDirection.IncomingRequest));
    }

    [Fact]
    public void CurrentUser_caches_id_and_rejects_bad_principal()
    {
        var accessor = new Accessor(new DefaultHttpContext {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "123")]))
        });
        var currentUser = new CurrentUser(accessor);
        Assert.Equal(123u, currentUser.Id);

        accessor.HttpContext = null;
        Assert.Equal(123u, currentUser.Id);

        var missing = Assert.Throws<ServiceException>(() => _ = new CurrentUser(new Accessor(null)).Id);
        Assert.Equal(StatusCodes.Status401Unauthorized, missing.StatusCode);

        var bad = Assert.Throws<ServiceException>(() => new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "not-a-uint")])).GetRequiredUserId());
        Assert.Equal(StatusCodes.Status401Unauthorized, bad.StatusCode);
    }

    [Fact]
    public void RequiresPaging_enforces_page_and_page_size()
    {
        var attr = new RequiresPagingAttribute();

        var valid = Executing(new Dictionary<string, object?> {
            ["query"] = new RequestQuery { Page = 1, PageSize = 10 }
        });
        attr.OnActionExecuting(valid);
        Assert.Null(valid.Result);

        var missing = Executing(new Dictionary<string, object?> { ["query"] = new RequestQuery() });
        attr.OnActionExecuting(missing);
        var badReq = Assert.IsType<BadRequestObjectResult>(missing.Result);
        var details = Assert.IsType<ValidationProblemDetails>(badReq.Value);
        Assert.Equal(StatusCodes.Status400BadRequest, details.Status);
        Assert.True(details.Errors.ContainsKey(nameof(RequestQuery.Page)));
        Assert.True(details.Errors.ContainsKey(nameof(RequestQuery.PageSize)));
        Assert.True(details.Extensions.ContainsKey("traceId"));

        Assert.Throws<InvalidOperationException>(() => attr.OnActionExecuting(Executing(new Dictionary<string, object?> { ["id"] = 1u })));
    }

    private static ActionExecutingContext Executing(IDictionary<string, object?> args)
    {
        var httpContext = new DefaultHttpContext {
            TraceIdentifier = "trace-123",
            Request = {
                Path = "/api/test"
            }
        };
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        return new ActionExecutingContext(actionContext, [], args, new object());
    }

    private sealed class SimpleValueProvider(string myKey, string? value) : IValueProvider {
        public bool ContainsPrefix(string prefix) => prefix == myKey;

        public ValueProviderResult GetValue(string key) => key == myKey && value is not null ? new ValueProviderResult(value, CultureInfo.InvariantCulture) : ValueProviderResult.None;
    }

    private sealed class Accessor(HttpContext? ctx) : IHttpContextAccessor {
        public HttpContext? HttpContext { get; set; } = ctx;
    }
}