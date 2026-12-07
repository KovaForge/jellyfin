using MediaBrowser.Common.Api;
using MediaBrowser.Controller.HostBlending;
using MediaBrowser.Model.HostBlending;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Api.Controllers;

/// <summary>
/// Exposes host hardware inspection and Symbiote Adaptation ("Host Blending") endpoints.
/// </summary>
[Route("System/HostBlending")]
[Authorize(Policy = Policies.FirstTimeSetupOrElevated)]
[Tags("System")]
public class HostBlendingController : BaseJellyfinApiController
{
    private readonly IHostBlendingService _hostBlendingService;

    /// <summary>
    /// Initializes a new instance of the <see cref="HostBlendingController"/> class.
    /// </summary>
    /// <param name="hostBlendingService">The host blending service.</param>
    public HostBlendingController(IHostBlendingService hostBlendingService)
    {
        _hostBlendingService = hostBlendingService;
    }

    /// <summary>
    /// Probes the host hardware and returns the Host Blending compatibility report.
    /// </summary>
    /// <response code="200">Host blending report returned.</response>
    /// <returns>The <see cref="HostBlendingReport"/>.</returns>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<HostBlendingReport> GetHostBlendingReport()
    {
        return Ok(_hostBlendingService.Analyze());
    }

    /// <summary>
    /// Applies recommended Host Blending settings to the Jellyfin configuration.
    /// </summary>
    /// <param name="request">Optional subset of setting keys to apply.</param>
    /// <response code="200">Updated host blending report returned.</response>
    /// <returns>The updated <see cref="HostBlendingReport"/>.</returns>
    [HttpPost("Apply")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<HostBlendingReport> ApplyHostBlending([FromBody] HostBlendingApplyRequest? request = null)
    {
        return Ok(_hostBlendingService.Apply(request?.SettingKeys));
    }
}
