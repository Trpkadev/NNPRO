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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Backend.UnitTests.Middleware;

public sealed class MiddlewareAndExceptionHandlerTests {
    #region ApiResponseWrapperFilter

    [Fact]
    public async Task ApiResponseWrapperFilter_WrapsPlainObjectAugmentsExistingWrapperAndSkipsNon2xx()
    {
        var fixedNow = new DateTimeOffset(2026, 6, 1, 15, 30, 0, TimeSpan.Zero);
        var filter = new ApiResponseWrapperFilter(new FakeTimeProvider(fixedNow));

        // 1. Plain 200 ObjectResult -> wrapped in Wrapper<string>
        var plainResult = new OkObjectResult("hello");
        var plainExecuted = await ExecuteFilterAsync(filter, plainResult);
        var wrappedResult = plainExecuted.Result.ShouldBeOfType<ObjectResult>();
        var wrapper = wrappedResult.Value.ShouldBeOfType<Wrapper<string>>();
        wrapper.Data.ShouldBe("hello");
        wrapper.Metadata.ShouldNotBeNull();
        wrapper.Metadata!.ServerInfo.ShouldNotBeNull();
        wrapper.Metadata.ServerInfo!.Timestamp.ShouldBe(fixedNow);
        wrapper.Metadata.ServerInfo.ExecutionTimeMs.ShouldBeGreaterThanOrEqualTo(0);

        // 2. Existing Wrapper<int> -> preserves data & metadata, attaches ServerInfo
        var existing = new Wrapper<int>(42, new Metadata { Pagination = new PaginationMetadata { Page = 1, PageSize = 10, TotalItems = 1 } });
        var existingExecuted = await ExecuteFilterAsync(filter, new OkObjectResult(existing));
        var existingVal = existingExecuted.Result.ShouldBeOfType<OkObjectResult>().Value.ShouldBeOfType<Wrapper<int>>();
        existingVal.Metadata!.Pagination!.TotalItems.ShouldBe(1);
        existingVal.Metadata.ServerInfo!.Timestamp.ShouldBe(fixedNow);

        // 3. Non-2xx (400) -> untouched
        var badReq = new BadRequestObjectResult("err");
        var badExecuted = await ExecuteFilterAsync(filter, badReq);
        badExecuted.Result.ShouldBeSameAs(badReq);

        // 4. Non-ObjectResult (204 NoContent) -> untouched
        var noContent = new NoContentResult();
        var noContentExecuted = await ExecuteFilterAsync(filter, noContent);
        noContentExecuted.Result.ShouldBeSameAs(noContent);
    }

    private static async Task<ActionExecutedContext> ExecuteFilterAsync(ApiResponseWrapperFilter filter, IActionResult actionResult)
    {
        var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());
        var executed = new ActionExecutedContext(actionContext, [], new object()) { Result = actionResult };

        await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));
        return executed;
    }

    #endregion

    #region LocalizedValidationMetadataProvider

    [Fact]
    public void LocalizedValidationMetadataProvider_AssignsLocalizedResourcesAndPreservesExplicitMessages()
    {
        var provider = new LocalizedValidationMetadataProvider();
        var explicitRequired = new RequiredAttribute { ErrorMessage = "Custom message" };
        var required = new RequiredAttribute();
        var range = new RangeAttribute(1, 10);
        var stringLengthNoMin = new StringLengthAttribute(20);
        var stringLengthWithMin = new StringLengthAttribute(20) { MinimumLength = 3 };
        var maxLength = new MaxLengthAttribute(10);
        var minLength = new MinLengthAttribute(2);
        // Note: EmailAddressAttribute and UrlAttribute set a non-null default ErrorMessage in DataTypeAttribute's ctor,
        // so ErrorMessage = null is needed to reach their localized mapping branches in LocalizedValidationMetadataProvider.
        var email = new EmailAddressAttribute { ErrorMessage = null };
        var url = new UrlAttribute { ErrorMessage = null };
        var regex = new RegularExpressionAttribute("^[a-z]+$");
        var compare = new CompareAttribute("Other");
        var creditCard = new CreditCardAttribute(); // unsupported -> ignored

        object[] attrs = [explicitRequired, required, range, stringLengthNoMin, stringLengthWithMin, maxLength, minLength, email, url, regex, compare, creditCard];
        var ctx = new ValidationMetadataProviderContext(ModelMetadataIdentity.ForType(typeof(string)), ModelAttributes.GetAttributesForType(typeof(string)));
        foreach (object a in attrs)
            ctx.ValidationMetadata.ValidatorMetadata.Add(a);

        provider.CreateValidationMetadata(ctx);

        explicitRequired.ErrorMessage.ShouldBe("Custom message");
        explicitRequired.ErrorMessageResourceName.ShouldBeNull();

        required.ErrorMessageResourceName.ShouldBe(nameof(Resources.ValidationRequired));
        range.ErrorMessageResourceName.ShouldBe(nameof(Resources.ValidationRange));
        stringLengthNoMin.ErrorMessageResourceName.ShouldBe(nameof(Resources.ValidationStringLength));
        stringLengthWithMin.ErrorMessageResourceName.ShouldBe(nameof(Resources.ValidationStringLengthWithMin));
        maxLength.ErrorMessageResourceName.ShouldBe(nameof(Resources.ValidationMaxLength));
        minLength.ErrorMessageResourceName.ShouldBe(nameof(Resources.ValidationMinLength));
        email.ErrorMessageResourceName.ShouldBe(nameof(Resources.ValidationEmailAddress));
        url.ErrorMessageResourceName.ShouldBe(nameof(Resources.ValidationUrl));
        regex.ErrorMessageResourceName.ShouldBe(nameof(Resources.ValidationRegularExpression));
        compare.ErrorMessageResourceName.ShouldBe(nameof(Resources.ValidationCompare));
        creditCard.ErrorMessageResourceName.ShouldBeNull();
    }

    #endregion

    #region Exception Handlers & ProblemDetailsWriter

    [Fact]
    public async Task ServiceExceptionHandler_HandlesServiceExceptionAndIgnoresOthers()
    {
        var handler = new ServiceExceptionHandler();
        var (ctx, body) = CreateHttpContext("/api/courses/9");

        (await handler.TryHandleAsync(ctx, new InvalidOperationException(), CancellationToken.None)).ShouldBeFalse();

        var handled = await handler.TryHandleAsync(ctx, ServiceException.Conflict("Already enrolled"), CancellationToken.None);
        handled.ShouldBeTrue();
        ctx.Response.StatusCode.ShouldBe(StatusCodes.Status409Conflict);

        var problem = await DeserializeProblemAsync(body);
        problem.Status.ShouldBe(409);
        problem.Title.ShouldBe("Already enrolled");
        problem.Detail.ShouldBe("Already enrolled");
        problem.Instance.ShouldBe("/api/courses/9");
    }

    [Fact]
    public async Task FilterSortPaginationAndGlobalExceptionHandlers_WriteExpectedProblemDetails()
    {
        // InvalidFilterExceptionHandler
        var (filterCtx, filterBody) = CreateHttpContext("/api/test");
        var filterHandler = new InvalidFilterExceptionHandler();
        (await filterHandler.TryHandleAsync(filterCtx, new Exception(), CancellationToken.None)).ShouldBeFalse();
        (await filterHandler.TryHandleAsync(filterCtx, new InvalidFilterException("badField"), CancellationToken.None)).ShouldBeTrue();
        filterCtx.Response.StatusCode.ShouldBe(400);
        (await DeserializeProblemAsync(filterBody)).Detail!.ShouldContain("badField");

        // InvalidSortExceptionHandler
        var (sortCtx, sortBody) = CreateHttpContext("/api/test");
        var sortHandler = new InvalidSortExceptionHandler();
        (await sortHandler.TryHandleAsync(sortCtx, new Exception(), CancellationToken.None)).ShouldBeFalse();
        (await sortHandler.TryHandleAsync(sortCtx, new InvalidSortException("badSort"), CancellationToken.None)).ShouldBeTrue();
        sortCtx.Response.StatusCode.ShouldBe(400);
        (await DeserializeProblemAsync(sortBody)).Detail!.ShouldContain("badSort");

        // PaginationNeededExceptionHandler
        var (pageCtx, pageBody) = CreateHttpContext("/api/test");
        var pageHandler = new PaginationNeededExceptionHandler();
        (await pageHandler.TryHandleAsync(pageCtx, new Exception(), CancellationToken.None)).ShouldBeFalse();
        (await pageHandler.TryHandleAsync(pageCtx, new PaginationNeededException(), CancellationToken.None)).ShouldBeTrue();
        pageCtx.Response.StatusCode.ShouldBe(400);
        (await DeserializeProblemAsync(pageBody)).Detail.ShouldBe(Resources.ErrorPaginationRequired);

        // GlobalExceptionHandler
        var (globalCtx, globalBody) = CreateHttpContext("/api/crash");
        var globalHandler = new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance);
        (await globalHandler.TryHandleAsync(globalCtx, new Exception("boom"), CancellationToken.None)).ShouldBeTrue();
        globalCtx.Response.StatusCode.ShouldBe(500);
        (await DeserializeProblemAsync(globalBody)).Status.ShouldBe(500);
    }

    [Fact]
    public async Task ProblemDetailsWriter_ThrowsWhenStatusIsNull()
    {
        var (ctx, _) = CreateHttpContext("/api/test");
        await Should.ThrowAsync<InvalidOperationException>(() =>
            ProblemDetailsWriter.WriteAsync(ctx, new ProblemDetails { Title = "No status" }, CancellationToken.None));
    }

    [Fact]
    public void ServiceException_FactoryMethods_AssignExpectedStatusCodes()
    {
        ServiceException.BadRequest("m").StatusCode.ShouldBe(400);
        ServiceException.Unauthorized("m").StatusCode.ShouldBe(401);
        ServiceException.Forbidden("m").StatusCode.ShouldBe(403);
        ServiceException.NotFound("m").StatusCode.ShouldBe(404);
        ServiceException.Conflict("m").StatusCode.ShouldBe(409);
    }

    private static (DefaultHttpContext Context, MemoryStream Body) CreateHttpContext(string path)
    {
        var body = new MemoryStream();
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = HttpMethods.Get;
        ctx.Request.Path = path;
        ctx.Response.Body = body;
        return (ctx, body);
    }

    private static async Task<ProblemDetails> DeserializeProblemAsync(MemoryStream body)
    {
        body.Position = 0;
        return (await JsonSerializer.DeserializeAsync<ProblemDetails>(body))!;
    }

    #endregion
}
