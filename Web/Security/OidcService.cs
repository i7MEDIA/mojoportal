#nullable enable
using IdentityModel;
using IdentityModel.Client;
using log4net;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using mojoPortal.Business.WebHelpers;
using mojoPortal.Web.Components;
using mojoPortal.Web.Framework;
using Newtonsoft.Json;
using System;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web;

namespace mojoPortal.Web.Security;

public class OidcService
{
	#region Private Fields

	private static readonly ILog _log = LogManager.GetLogger(typeof(OidcService));
	private static readonly HttpClient _httpClient = new();
	private readonly DiscoveryCache _discoveryCache;
	private readonly JsonWebKeyCache _jsonWebKeyCache;
	private readonly string _issuer;
	private readonly string _clientId;
	private readonly string _clientSecret;
	private readonly string _scopes;
	private readonly bool _validateIssuer;

	private const string TOKEN_SESSION_COOKIE = "ExternalLogin:SessionId";
	private const string TOKEN_SESSION_CACHE_PREFIX = "OidcSession:";
	private const string TOKEN_KEY_AUTH_STATE = "ExternalLogin:AuthState";

	#endregion


	#region Public Properties

	public JsonWebToken? AccessToken => ReadAccessToken();
	public JsonWebToken? IdentityToken => ReadIdentityToken();

	#endregion


	public OidcService(AppConfig.OAuthConfiguration model)
	{
		_discoveryCache = new(
			model.Authority,
			new DiscoveryPolicy
			{
				ValidateIssuerName = model.ValidateIssuer,
				ValidateEndpoints = model.ValidateEndpoints,
			}
		);
		_jsonWebKeyCache = new(_discoveryCache);
		_issuer = model.Authority;
		_clientId = model.ClientId;
		_clientSecret = model.ClientSecret;
		_scopes = string.IsNullOrWhiteSpace(model.Scopes) ? "openid profile email offline_access" : model.Scopes;
		_validateIssuer = model.ValidateIssuer;

		PageUrlService.Overrides.LoginLink = "~/ExternalLogin/Login";
		PageUrlService.Overrides.LoginLinkProcessor = (url) => url.ToLinkBuilder().ToString();
		PageUrlService.Overrides.LoginLinkWithReturnUrlProcessor = (url, returnUrl) =>
			string.IsNullOrWhiteSpace(returnUrl)
				? url.ToLinkBuilder().ToString()
				: url.ToLinkBuilder().ReturnUrl(returnUrl).ToString();

		PageUrlService.Overrides.RegisterLink = "placeholder";
		//PageUrlService.Overrides.RegisterLinkProcessor = (url) => GetLoginUrl().Replace("/auth", "/registrations");
		PageUrlService.Overrides.RegisterLinkProcessor = (url) => Task.Run(() => GetRegistrationUrlAsync()).GetAwaiter().GetResult();

		PageUrlService.Overrides.ExternalLoginCallbackLink = "~/ExternalLogin/Callback";
		PageUrlService.Overrides.ExternalLoginCallbackLinkProcessor = (url) => url.ToLinkBuilder().ToString();

		PageUrlService.Overrides.LogoutLink = "~/ExternalLogin/Logout";
		PageUrlService.Overrides.LogoutLinkProcessor = (url) => url.ToLinkBuilder().ReturnUrl(PageUrlService.GetLoginRedirectLink()).ToString();
	}


	#region Public Methods

	public async Task<string> GetLoginUrlAsync(string? returnUrl = null)
	{
		var disco = await GetDiscoveryDocumentAsync();

		if (disco.IsError || string.IsNullOrWhiteSpace(disco.AuthorizeEndpoint))
		{
			throw new InvalidOperationException($"Unable to determine OIDC authorization endpoint for authority '{_issuer}': {disco.Error}");
		}

		var state = CreateRandomToken(16);
		var nonce = CreateRandomToken(16);
		var codeVerifier = CreateRandomToken(32);
		var codeChallenge = ComputeCodeChallenge(codeVerifier);

		SetAuthStateCookie(state, nonce, codeVerifier, returnUrl);

		var requestUrl = new RequestUrl(disco.AuthorizeEndpoint!);

		return requestUrl.CreateAuthorizeUrl(
			clientId: _clientId,
			responseType: "code",
			redirectUri: PageUrlService.GetExternalLoginCallbackLink(),
			state: state,
			nonce: nonce,
			codeChallenge: codeChallenge,
			codeChallengeMethod: OidcConstants.CodeChallengeMethods.Sha256,
			scope: _scopes
		);
	}


	public async Task<string> GetRegistrationUrlAsync()
	{
		var disco = await GetDiscoveryDocumentAsync();

		if (disco.IsError || string.IsNullOrWhiteSpace(disco.RegistrationEndpoint))
		{
			return string.Empty;
		}

		return disco.RegistrationEndpoint ?? string.Empty;
	}


	public async Task<(bool Success, string? ErrorTitle, string? ErrorMessage, string? ReturnUrl)> GetTokensByCodeAsync(
		string iss,
		string code,
		string? state = null
	)
	{
		var authState = ReadAndClearAuthStateCookie();

		if (authState is null || !string.Equals(authState.State, state, StringComparison.Ordinal))
		{
			return (false, "Invalid login state.", "The login state did not match or has expired.", null);
		}

		var disco = await GetDiscoveryDocumentAsync();

		if (_validateIssuer && !string.IsNullOrWhiteSpace(iss) && !string.Equals(iss, disco.Issuer, StringComparison.Ordinal))
		{
			return (false, "Invalid issuer.", "The identity provider issuer did not match the configured authority.", null);
		}

		var tokens = await GetTokensByCodeAsync(code, authState.CodeVerifier);
		var tokenToValidate = !string.IsNullOrWhiteSpace(tokens?.IdentityToken)
			? tokens!.IdentityToken!
			: tokens?.AccessToken!;

		try
		{
			_ = await ValidateTokenAsync(tokenToValidate, expectedNonce: authState.Nonce);
		}
		catch (Exception e)
		{
			return (false, "There was an issue validating your access token.", e.Message, null);
		}

		SetTokenCookies(
			tokens?.AccessToken ?? string.Empty,
			tokens?.IdentityToken ?? string.Empty,
			tokens?.RefreshToken ?? string.Empty
		);

		return (true, null, null, authState.ReturnUrl);
	}


	/// <summary>
	/// Authenticates user and returns whether the current token/session is valid.
	/// </summary>
	public async Task<bool> IsAuthenticated()
	{
		var session = GetTokenSession();
		var tokenString = !string.IsNullOrWhiteSpace(session?.IdentityToken)
			? session!.IdentityToken
			: session?.AccessToken;

		if (string.IsNullOrWhiteSpace(tokenString))
		{
			return false;
		}

		// If there is a token, validate it. Expired tokens attempt a refresh; other failures are handled by the caller.
		try
		{
			await ValidateTokenAsync(tokenString!);
		}
		catch (SecurityTokenExpiredException)
		{
			var refreshToken = session?.RefreshToken;

			if (string.IsNullOrWhiteSpace(refreshToken))
			{
				ClearTokenCookies();
				return false;
			}

			try
			{
				var tokens = await GetTokensByRefreshToken(refreshToken);
				var refreshedToken = !string.IsNullOrWhiteSpace(tokens?.IdentityToken)
					? tokens!.IdentityToken!
					: tokens?.AccessToken;

				if (string.IsNullOrWhiteSpace(refreshedToken))
				{
					ClearTokenCookies();
					return false;
				}

				await ValidateTokenAsync(refreshedToken!);

				SetTokenCookies(
					tokens?.AccessToken ?? string.Empty,
					tokens?.IdentityToken ?? string.Empty,
					tokens?.RefreshToken ?? refreshToken
				);
			}
			catch (Exception e)
			{
				_log.Warn("Failed to refresh expired OIDC token.", e);
				ClearTokenCookies();
				return false;
			}
		}

		return true;
	}


	public async Task<bool> ValidateTokenAsync(string token, string? expectedNonce = null)
	{
		var jwt = ReadToken(token);

		await _jsonWebKeyCache.VerifyCache(jwt.Kid);

		var disco = await GetDiscoveryDocumentAsync();
		var validIssuer = !string.IsNullOrWhiteSpace(disco.Issuer) ? disco.Issuer : _issuer;

		var validationParameters = new TokenValidationParameters
		{
			ValidateAudience = true,
			ValidAudience = _clientId,
			ValidateIssuer = _validateIssuer,
			ValidIssuer = validIssuer,
			ValidateIssuerSigningKey = true,
			ValidateLifetime = true,
			IssuerSigningKeys = _jsonWebKeyCache.Keys,
		};
		var handler = new JsonWebTokenHandler();
		var result = await handler.ValidateTokenAsync(jwt, validationParameters);

		if (!result.IsValid)
		{
			throw result.Exception;
		}

		if (!string.IsNullOrWhiteSpace(expectedNonce))
		{
			var tokenNonce = jwt.Claims.FirstOrDefault(x => x.Type.Equals("nonce", StringComparison.Ordinal))?.Value;

			if (!string.Equals(tokenNonce, expectedNonce, StringComparison.Ordinal))
			{
				throw new SecurityTokenValidationException("The token nonce did not match the expected value.");
			}
		}

		return true;
	}


	public void ClearSession() => ClearTokenCookies();


	public async Task<string?> Logout()
	{
		var disco = await GetDiscoveryDocumentAsync();
		var postLogoutRedirectUri = SiteUtils.GetNavigationSiteRoot();
		var idTokenHint = GetTokenSession()?.IdentityToken;

		ClearTokenCookies();

		if (disco.IsError || string.IsNullOrWhiteSpace(disco.EndSessionEndpoint))
		{
			return postLogoutRedirectUri;
		}

		var requestUrl = new RequestUrl(disco.EndSessionEndpoint!);

		return requestUrl.CreateEndSessionUrl(
			idTokenHint: idTokenHint,
			postLogoutRedirectUri: postLogoutRedirectUri
		);
	}

	#endregion


	#region Private Methods

	private async Task<DiscoveryDocumentResponse> GetDiscoveryDocumentAsync()
	{
		var disco = await _discoveryCache.GetAsync();

		if (disco.IsError)
		{
			_log.Error($"OIDC discovery failed for authority '{_issuer}': {disco.Error}");
		}

		return disco;
	}


	private async Task<TokenResponse?> GetTokensByCodeAsync(string code, string? codeVerifier = null)
	{
		var disco = await GetDiscoveryDocumentAsync();

		if (disco.IsError || string.IsNullOrWhiteSpace(disco.TokenEndpoint))
		{
			throw new InvalidOperationException($"Unable to determine OIDC token endpoint for authority '{_issuer}': {disco.Error}");
		}

		var response = await _httpClient.RequestAuthorizationCodeTokenAsync(new AuthorizationCodeTokenRequest
		{
			Address = disco.TokenEndpoint,
			ClientId = _clientId,
			ClientSecret = _clientSecret,
			Code = code,
			CodeVerifier = codeVerifier,
			RedirectUri = PageUrlService.GetExternalLoginCallbackLink(),
		});

		if (response.IsError)
		{
			throw new Exception(response.ErrorDescription);
		}

		return response;
	}


	private async Task<TokenResponse?> GetTokensByRefreshToken(string refreshToken)
	{
		var disco = await GetDiscoveryDocumentAsync();

		if (disco.IsError || string.IsNullOrWhiteSpace(disco.TokenEndpoint))
		{
			throw new InvalidOperationException($"Unable to determine OIDC token endpoint for authority '{_issuer}': {disco.Error}");
		}

		var response = await _httpClient.RequestRefreshTokenAsync(new RefreshTokenRequest
		{
			Address = disco.TokenEndpoint,
			ClientId = _clientId,
			ClientSecret = _clientSecret,
			RefreshToken = refreshToken
		});

		if (response.IsError)
		{
			throw new Exception(response.ErrorDescription);
		}

		return response;
	}


	private JsonWebToken ReadToken(string token)
	{
		var handler = new JsonWebTokenHandler();

		return handler.ReadJsonWebToken(token);
	}


	private JsonWebToken? ReadAccessToken(string? accessToken = null)
	{
		accessToken ??= GetTokenSession()?.AccessToken;

		if (string.IsNullOrWhiteSpace(accessToken))
		{
			return null;
		}

		return ReadToken(accessToken!);
	}


	private JsonWebToken? ReadIdentityToken(string? identityToken = null)
	{
		identityToken ??= GetTokenSession()?.IdentityToken;

		if (string.IsNullOrWhiteSpace(identityToken))
		{
			return null;
		}

		return ReadToken(identityToken!);
	}


	private void SetTokenCookies(
		string accessToken,
		string identityToken,
		string refreshToken
	)
	{
		var sessionId = GetCurrentSessionId();
		if (string.IsNullOrWhiteSpace(sessionId))
		{
			sessionId = CreateRandomToken(32);
		}

		var session = new OidcTokenSession
		{
			AccessToken = accessToken,
			IdentityToken = identityToken,
			RefreshToken = refreshToken,
		};

		HttpRuntime.Cache.Insert(
			key: $"{TOKEN_SESSION_CACHE_PREFIX}{sessionId}",
			value: session,
			dependencies: null,
			absoluteExpiration: System.Web.Caching.Cache.NoAbsoluteExpiration,
			slidingExpiration: TimeSpan.FromHours(8)
		);

		var context = HttpContext.Current;
		if (context is not null)
		{
			context.Items[TOKEN_SESSION_COOKIE] = sessionId;
			context.Response.Cookies.Set(new HttpCookie(TOKEN_SESSION_COOKIE, sessionId!)
			{
				HttpOnly = true,
				Secure = context.Request.IsSecureConnection,
				SameSite = SameSiteMode.Lax,
				Expires = DateTime.UtcNow.AddHours(8),
			});
		}
	}


	private static string? GetCurrentSessionId()
	{
		var context = HttpContext.Current;
		if (context?.Items[TOKEN_SESSION_COOKIE] is string itemSessionId && !string.IsNullOrWhiteSpace(itemSessionId))
		{
			return itemSessionId;
		}

		return CookieHelper.GetCookieValue(TOKEN_SESSION_COOKIE);
	}


	private static OidcTokenSession? GetTokenSession()
	{
		var sessionId = GetCurrentSessionId();
		if (string.IsNullOrWhiteSpace(sessionId))
		{
			return null;
		}

		return HttpRuntime.Cache.Get($"{TOKEN_SESSION_CACHE_PREFIX}{sessionId}") as OidcTokenSession;
	}


	private void ClearTokenCookies()
	{
		var sessionId = GetCurrentSessionId();
		if (!string.IsNullOrWhiteSpace(sessionId))
		{
			HttpRuntime.Cache.Remove($"{TOKEN_SESSION_CACHE_PREFIX}{sessionId}");
		}

		var context = HttpContext.Current;
		if (context is not null)
		{
			context.Items.Remove(TOKEN_SESSION_COOKIE);
		}

		if (CookieHelper.CookieExists(TOKEN_SESSION_COOKIE))
		{
			CookieHelper.ExpireCookie(TOKEN_SESSION_COOKIE);
		}

		if (CookieHelper.CookieExists(TOKEN_KEY_AUTH_STATE))
		{
			CookieHelper.ExpireCookie(TOKEN_KEY_AUTH_STATE);
		}

		var siteSettings = CacheHelper.GetCurrentSiteSettings();
		if (siteSettings is not null)
		{
			var roleCookieName = SiteUtils.GetRoleCookieName(siteSettings);
			if (CookieHelper.CookieExists(roleCookieName))
			{
				CookieHelper.ExpireCookie(roleCookieName);
			}
		}
	}


	private static string CreateRandomToken(int byteLength)
	{
		var bytes = new byte[byteLength];
		using var rng = RandomNumberGenerator.Create();
		rng.GetBytes(bytes);

		return Base64UrlEncoder.Encode(bytes);
	}


	private static string ComputeCodeChallenge(string codeVerifier)
	{
		using var sha256 = SHA256.Create();
		var hash = sha256.ComputeHash(Encoding.ASCII.GetBytes(codeVerifier));

		return Base64UrlEncoder.Encode(hash);
	}


	private static void SetAuthStateCookie(string state, string nonce, string codeVerifier, string? returnUrl)
	{
		var context = HttpContext.Current;
		if (context is null)
		{
			return;
		}

		var payload = JsonConvert.SerializeObject(new OidcAuthState
		{
			State = state,
			Nonce = nonce,
			CodeVerifier = codeVerifier,
			ReturnUrl = returnUrl,
		});

		context.Response.Cookies.Set(new HttpCookie(TOKEN_KEY_AUTH_STATE, payload)
		{
			HttpOnly = true,
			Secure = context.Request.IsSecureConnection,
			SameSite = SameSiteMode.Lax,
			Expires = DateTime.UtcNow.AddMinutes(15),
		});
	}


	private static OidcAuthState? ReadAndClearAuthStateCookie()
	{
		var raw = CookieHelper.GetCookieValue(TOKEN_KEY_AUTH_STATE);

		if (CookieHelper.CookieExists(TOKEN_KEY_AUTH_STATE))
		{
			CookieHelper.ExpireCookie(TOKEN_KEY_AUTH_STATE);
		}

		if (string.IsNullOrWhiteSpace(raw))
		{
			return null;
		}

		try
		{
			return JsonConvert.DeserializeObject<OidcAuthState>(raw);
		}
		catch
		{
			return null;
		}
	}

	#endregion


	private sealed class OidcAuthState
	{
		public string State { get; set; } = string.Empty;
		public string Nonce { get; set; } = string.Empty;
		public string CodeVerifier { get; set; } = string.Empty;
		public string? ReturnUrl { get; set; }
	}


	private sealed class OidcTokenSession
	{
		public string AccessToken { get; set; } = string.Empty;
		public string IdentityToken { get; set; } = string.Empty;
		public string RefreshToken { get; set; } = string.Empty;
	}
}
