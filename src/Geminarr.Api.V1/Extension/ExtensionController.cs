using Geminarr.Core.Extension;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Geminarr.Api.V1.Extension;

/// <summary>What Geminarr answers to a push that it took: the conversations of the list that it wants read now, and whether it asks for a round of reading now or for the account to be signed out (ADR 0022).</summary>
public sealed record ExtensionPushResponse(IReadOnlyList<string> Open, bool Round, bool SignOut, IReadOnlyList<string> Anchored, bool More);

/// <summary>
/// The door of the extension that reads the assistant in the browser container (ADR 0022). It is not the operator's: the extension has no session, it presents a token that it was given by the policy of
/// its browser, so these routes are open to the sign-in and closed to anyone without the token. What a conversation said is never logged or sent back.
/// </summary>
[ApiController]
[Route(ExtensionRoutes.Base)]
public sealed partial class ExtensionController : ControllerBase
{
    /// <summary>A whole conversation is at most <see cref="ExtensionService.MaxConversationLength"/> characters; the body of a push is bounded a little above what that can be once it is JSON.</summary>
    private const int MaxBodyBytes = 8 * 1024 * 1024;

    private readonly ExtensionService _service;
    private readonly ILogger<ExtensionController> _logger;

    public ExtensionController(ExtensionService service, ILogger<ExtensionController> logger)
    {
        _service = service;
        _logger = logger;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The extension sent something that Geminarr does not take ({Kind}).")]
    private partial void LogRefusedContent(string kind);

    // The step is one of three words of ours (the service refuses any other): it says where the page stopped being what the extension knows, never what the page showed.
    [LoggerMessage(Level = LogLevel.Warning, Message = "The page of the assistant is not what the extension knows (step: {Step}).")]
    private partial void LogBroken(string step);

    // A conversation that shows no turn, and what its page looked like (ADR 0031): counts and booleans only.
    [LoggerMessage(Level = LogLevel.Warning, Message = "A conversation shows no turn (page moved: {Moved}; {Elements} turn elements, {Turns} with a text; account shown: {SignedIn}).")]
    private partial void LogNoTurn(bool? moved, int? elements, int? turns, bool? signedIn);

    // How a conversation was read, in one of three words of ours: the whole of it, its end only (it joined what Geminarr holds), or an end that did not join (the whole is asked for next). Never what it said.
    [LoggerMessage(Level = LogLevel.Information, Message = "A conversation was read ({How}).")]
    private partial void LogConversation(string how);

    // How a list was read (ADR 0029), so that a list that comes back empty says why: how many conversations, why the reading stopped (the list ended, was empty, or was still growing when the time ran out: then it is not
    // the whole history), how long the first one took, how many scrolls, whether the page was shown and how wide, and how many conversations were asked for. Words of ours and numbers only: no title, no id.
    [LoggerMessage(Level = LogLevel.Information, Message = "The extension listed {Listed} conversations (ended: {Ended}; first after {FirstAfterMs} ms; {Scrolls} scrolls; page {Page}, {Width} px wide); asked for {Asked}.")]
    private partial void LogList(int listed, string ended, int? firstAfterMs, int? scrolls, string page, int? width, int asked);

    /// <summary>How the page of a list was: shown or hidden, its side panel, its window. Words of ours only.</summary>
    private static string PageOf(ListReport? report) => $"{Word(report?.Visibility)}, panel {Word(report?.Panel)}, window {Word(report?.Window)}";

    /// <summary>A word that the extension sends, kept only when it is a short word of lower-case letters: what comes from the browser is never written as it came.</summary>
    internal static string Word(string? word) => word is { Length: > 0 and <= 16 } && word.All(char.IsAsciiLetterLower) ? word : "unknown";

    private static string HowRead(ExtensionPushRequest request, ExtensionPushResult result)
    {
        if (result.More)
        {
            return "end-does-not-join";
        }

        return request.Complete == false ? "end" : "whole";
    }

    /// <summary>What the extension read: that nobody is signed in, the list of conversations, one conversation, or that the page is not what it knows.</summary>
    [HttpPost(ExtensionRoutes.Push)]
    [AllowAnonymous]
    [RequireExtensionToken]
    [RequestSizeLimit(MaxBodyBytes)]
    [ProducesResponseType<ExtensionPushResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Push([FromBody] ExtensionPushRequest? request, CancellationToken cancellationToken)
    {
        var result = await _service.HandleAsync(request ?? new ExtensionPushRequest(null, null, null, null, null, null, null), cancellationToken);
        if (result.Accepted)
        {
            if (request is { Kind: "broken", Step: ExtensionBrokenSteps.Turns, Facts: { } facts })
            {
                LogNoTurn(facts.Moved, facts.Elements, facts.Turns, facts.SignedIn);
            }
            else if (request is { Kind: "broken", Step: { } step })
            {
                LogBroken(step);
            }

            if (request is { Kind: "conversation" })
            {
                LogConversation(HowRead(request, result));
            }

            if (request is { Kind: "list", Items: { } items })
            {
                var report = request.Report;
                LogList(items.Count, Word(report?.Ended), report?.FirstAfterMs, report?.Scrolls, PageOf(report), report?.Width, result.Open.Count);
            }

            return Ok(new ExtensionPushResponse(result.Open, result.Round, result.SignOut, result.Anchored ?? [], result.More));
        }

        // The kind is one of five words of ours or nothing: what the content said is not repeated.
        LogRefusedContent(request?.Kind is "state" or "list" or "conversation" or "broken" or "unfinished" or "hello" or "page" or "listen" ? request.Kind : "unknown");
        return Problem(statusCode: StatusCodes.Status400BadRequest, title: result.Problem);
    }
}
