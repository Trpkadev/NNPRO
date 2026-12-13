using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Backend.Exceptions;
using Backend.Middleware;
using Backend.Models.DTOs.Response;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backend.Tests;

public class MiddlewareAndExceptionHandlerTests {

    [Fact]
    public async Task ApiResponseWrapper_wraps_2xx_objects_and_skips_errors()
    {
        var now = new DateTimeOffset(2026, 6, 1, 15, 30, 0, TimeSpan.Zero);
        var filter = new ApiResponseWrapperFilter(new FixedClock(now), new TestHostEnvironment());

        var plain = await RunFilter(filter, new OkObjectResult("hello"));
        var wrapped = Assert.IsType<ObjectResult>(plain.Result);
        var wrapper = Assert.IsType<Wrapper<string>>(wrapped.Value);
        Assert.Equal("hello", wrapper.Data);
        Assert.NotNull(wrapper.Metadata?.ServerInfo);
        Assert.Equal(now, wrapper.Metadata.ServerInfo.Timestamp);
        Assert.True(wrapper.Metadata.ServerInfo.ExecutionTimeMs >= 0);

        var existing = new Wrapper<int>(42, new Metadata {
            Pagination = new PaginationMetadata { Page = 1, PageSize = 10, TotalItems = 1 }
        });
        var existingResult = await RunFilter(filter, new OkObjectResult(existing));
        var existingVal = Assert.IsType<Wrapper<int>>(Assert.IsType<OkObjectResult>(existingResult.Result).Value);
        Assert.Equal(1, existingVal.Metadata!.Pagination!.TotalItems);
        Assert.Equal(now, existingVal.Metadata.ServerInfo!.Timestamp);

        var bad = new BadRequestObjectResult("err");
        Assert.Same(bad, (await RunFilter(filter, bad)).Result);

        var noContent = new NoContentResult();
        Assert.Same(noContent, (await RunFilter(filter, noContent)).Result);
    }

    [Fact]
    public void LocalizedValidationMetadataProvider_maps_common_attributes()
    {
        var provider = new LocalizedValidationMetadataProvider();
        var explicitRequired = new RequiredAttribute { ErrorMessage = @"Custom message" };
        var required = new RequiredAttribute();
        var range = new RangeAttribute(1, 10);
        var stringLengthNoMin = new StringLengthAttribute(20);
        var stringLengthWithMin = new StringLengthAttribute(20) { MinimumLength = 3 };
        var maxLength = new MaxLengthAttribute(10);
        var minLength = new MinLengthAttribute(2);
        var email = new EmailAddressAttribute { ErrorMessage = null };
        var url = new UrlAttribute { ErrorMessage = null };
        var regex = new RegularExpressionAttribute("^[a-z]+$");
        var compare = new CompareAttribute("Other");
        var creditCard = new CreditCardAttribute();

        var ctx = new ValidationMetadataProviderContext(ModelMetadataIdentity.ForType(typeof(string)), ModelAttributes.GetAttributesForType(typeof(string)));
        foreach (object a in new object[] {
                     explicitRequired, required, range, stringLengthNoMin, stringLengthWithMin,
                     maxLength, minLength, email, url, regex, compare, creditCard
                 })
            ctx.ValidationMetadata.ValidatorMetadata.Add(a);

        provider.CreateValidationMetadata(ctx);

        Assert.Equal("Custom message", explicitRequired.ErrorMessage);
        Assert.Null(explicitRequired.ErrorMessageResourceName);
        Assert.Equal(nameof(Resources.ValidationRequired), required.ErrorMessageResourceName);
        Assert.Equal(nameof(Resources.ValidationRange), range.ErrorMessageResourceName);
        Assert.Equal(nameof(Resources.ValidationStringLength), stringLengthNoMin.ErrorMessageResourceName);
        Assert.Equal(nameof(Resources.ValidationStringLengthWithMin), stringLengthWithMin.ErrorMessageResourceName);
        Assert.Equal(nameof(Resources.ValidationMaxLength), maxLength.ErrorMessageResourceName);
        Assert.Equal(nameof(Resources.ValidationMinLength), minLength.ErrorMessageResourceName);
        Assert.Equal(nameof(Resources.ValidationEmailAddress), email.ErrorMessageResourceName);
        Assert.Equal(nameof(Resources.ValidationUrl), url.ErrorMessageResourceName);
        Assert.Equal(nameof(Resources.ValidationRegularExpression), regex.ErrorMessageResourceName);
        Assert.Equal(nameof(Resources.ValidationCompare), compare.ErrorMessageResourceName);
        Assert.Null(creditCard.ErrorMessageResourceName);
    }

    [Fact]
    public async Task ServiceExceptionHandler_writes_conflict_problem()
    {
        var handler = new ServiceExceptionHandler();
        var (ctx, body) = Http("/api/courses/9");

        Assert.False(await handler.TryHandleAsync(ctx, new InvalidOperationException(), CancellationToken.None));

        Assert.True(await handler.TryHandleAsync(ctx, ServiceException.Conflict("Already enrolled"), CancellationToken.None));
        Assert.Equal(StatusCodes.Status409Conflict, ctx.Response.StatusCode);

        var problem = await ReadProblem(body);
        Assert.Equal(409, problem.Status);
        Assert.Equal("Already enrolled", problem.Title);
        Assert.Equal("/api/courses/9", problem.Instance);
    }

    [Fact]
    public async Task Filter_sort_pagination_and_global_handlers()
    {
        var filterHandler = new InvalidFilterExceptionHandler();
        var (filterCtx, filterBody) = Http("/api/test");
        Assert.False(await filterHandler.TryHandleAsync(filterCtx, new Exception(), CancellationToken.None));
        Assert.True(await filterHandler.TryHandleAsync(filterCtx, new InvalidFilterException("badField"), CancellationToken.None));
        Assert.Equal(400, filterCtx.Response.StatusCode);
        Assert.Contains("badField", (await ReadProblem(filterBody)).Detail!);

        var sortHandler = new InvalidSortExceptionHandler();
        var (sortCtx, sortBody) = Http("/api/test");
        Assert.False(await sortHandler.TryHandleAsync(sortCtx, new Exception(), CancellationToken.None));
        Assert.True(await sortHandler.TryHandleAsync(sortCtx, new InvalidSortException("badSort"), CancellationToken.None));
        Assert.Equal(400, sortCtx.Response.StatusCode);
        Assert.Contains("badSort", (await ReadProblem(sortBody)).Detail!);

        var pageHandler = new PaginationNeededExceptionHandler();
        var (pageCtx, pageBody) = Http("/api/test");
        Assert.False(await pageHandler.TryHandleAsync(pageCtx, new Exception(), CancellationToken.None));
        Assert.True(await pageHandler.TryHandleAsync(pageCtx, new PaginationNeededException(), CancellationToken.None));
        Assert.Equal(400, pageCtx.Response.StatusCode);
        Assert.Equal(Resources.ErrorPaginationRequired, (await ReadProblem(pageBody)).Detail);

        var globalHandler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);
        var (globalCtx, globalBody) = Http("/api/crash");
        Assert.True(await globalHandler.TryHandleAsync(globalCtx, new Exception("boom"), CancellationToken.None));
        Assert.Equal(500, globalCtx.Response.StatusCode);
        Assert.Equal(500, (await ReadProblem(globalBody)).Status);
    }

    [Fact]
    public async Task ProblemDetailsWriter_requires_status()
    {
        var (ctx, _) = Http("/api/test");
        await Assert.ThrowsAsync<InvalidOperationException>(() => ProblemDetailsWriter.WriteAsync(ctx, new ProblemDetails { Title = "No status" }, CancellationToken.None));
    }

    [Fact]
    public void ServiceException_factories_set_status_codes()
    {
        Assert.Equal(400, ServiceException.BadRequest("m").StatusCode);
        Assert.Equal(401, ServiceException.Unauthorized("m").StatusCode);
        Assert.Equal(403, ServiceException.Forbidden("m").StatusCode);
        Assert.Equal(404, ServiceException.NotFound("m").StatusCode);
        Assert.Equal(409, ServiceException.Conflict("m").StatusCode);
    }

    private async static Task<ActionExecutedContext> RunFilter(ApiResponseWrapperFilter filter, IActionResult result)
    {
        var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());
        var executed = new ActionExecutedContext(actionContext, [], new object()) { Result = result };
        await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));
        return executed;
    }

    private static (DefaultHttpContext Context, MemoryStream Body) Http(string path)
    {
        var body = new MemoryStream();
        var services = new ServiceCollection();
        services.AddSingleton<IHostEnvironment>(new TestHostEnvironment());
        var ctx = new DefaultHttpContext {
            RequestServices = services.BuildServiceProvider(),
            Request = {
                Method = HttpMethods.Get,
                Path = path
            },
            Response = {
                Body = body
            }
        };
        return (ctx, body);
    }

    private async static Task<ProblemDetails> ReadProblem(MemoryStream body)
    {
        body.Position = 0;
        return (await JsonSerializer.DeserializeAsync<ProblemDetails>(body))!;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class TestHostEnvironment : IHostEnvironment {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "Backend.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}