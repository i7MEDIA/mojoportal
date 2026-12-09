#nullable enable
using log4net;
using mojoPortal.Web.Components;
using mojoPortal.Web.Models;
using System;
using System.Threading.Tasks;
using System.Web.Http;
using System.Web.Mvc;

namespace mojoPortal.Web.Controllers;

public class ExternalLoginController : Controller
{
	private static readonly ILog _Log = LogManager.GetLogger(typeof(ExternalLoginController));

	public async Task<ActionResult> Login(string? returnUrl = null)
	{
		var loginUrl = await Global.OidcService.GetLoginUrlAsync(returnUrl);

		return Redirect(loginUrl);
	}


	public async Task<ActionResult> Callback(
		[FromUri]
		string? iss,
		string? code,
		string? state = null,
		string? error = null,
		string? error_description = null,
		string? returnurl = null
	)
	{
		if (!string.IsNullOrWhiteSpace(error) || string.IsNullOrWhiteSpace(code))
		{
			var errorIncident = Guid.NewGuid();
			var description = error_description ?? error ?? "No authorization code was returned by the identity provider.";

			_Log.Error($"(Incident {errorIncident}) Identity provider returned an error: {description}");

			return RedirectToAction(
				"Error",
				"ExternalLogin",
				new
				{
					IncidentNumber = errorIncident,
					Title = error ?? "External Login Error",
					Message = description,
				}
			);
		}

		var (success, errorTitle, errorMessage, stateReturnUrl) = await Global.OidcService.GetTokensByCodeAsync(iss ?? string.Empty, code!, state);

		if (success)
		{
			var link = PageUrlService.GetLoginRedirectLink();
			var targetReturnUrl = !string.IsNullOrWhiteSpace(stateReturnUrl) ? stateReturnUrl : returnurl;

			if (!string.IsNullOrWhiteSpace(targetReturnUrl) && Url.IsLocalUrl(targetReturnUrl))
			{
				link = targetReturnUrl!;
			}

			return Redirect(link);
		}

		var incidentNumber = Guid.NewGuid();

		_Log.Error($"(Incident {incidentNumber}) There was an issue with the identity provider: {errorMessage}");

		return RedirectToAction(
			"Error",
			"ExternalLogin",
			new
			{
				IncidentNumber = incidentNumber,
				Title = errorTitle,
				Message = errorMessage,
			}
		);
	}


	public async Task<ActionResult> Logout()
	{
		var logoutLink = await Global.OidcService.Logout();

		return Redirect(logoutLink);
	}


	public ActionResult Error(Guid incidentNumber, string title, string message)
	{
		return View(new ExternalLoginErrorModel
		{
			IncidentNumber = incidentNumber,
			Title = title,
			Message = message,
		});
	}
}
