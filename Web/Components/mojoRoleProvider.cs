#nullable enable
using log4net;
using mojoPortal.Business;
using mojoPortal.Business.WebHelpers;
using mojoPortal.Web.Framework;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Data;
using System.Linq;
using System.Security.Cryptography;
using System.Web;
using System.Web.Security;


namespace mojoPortal.Web;

public class mojoRoleProvider : RoleProvider
{
	private static readonly ILog log = LogManager.GetLogger(typeof(mojoRoleProvider));
	private string applicationName = "unknown";


	public mojoRoleProvider()
	{ }


	public override string ApplicationName
	{
		get
		{
			if (HttpContext.Current != null)
			{
				var siteSettings = CacheHelper.GetCurrentSiteSettings();

				if (siteSettings != null)
				{
					applicationName = siteSettings.SiteName;
				}
			}

			return applicationName;
		}
		set
		{
			applicationName = value;
		}
	}


	/// <summary>
	/// Get any needed parameters from config section
	/// </summary>
	/// <param name="name">name of the provider</param>
	/// <param name="config">configuration collection</param>
	public override void Initialize(string name, NameValueCollection config)
	{
		base.Initialize(name, config);
	}


	private static string GetRoleCookieSalt(SiteUser user)
	{
		if (!string.IsNullOrWhiteSpace(user.PasswordSalt))
		{
			return user.PasswordSalt;
		}

		return user.UserGuid != Guid.Empty ? user.UserGuid.ToString() : string.Empty;
	}


	private static int GetRoleSiteId(SiteSettings siteSettings)
	{
		return AppConfig.MultiTenancy.RelatedSites.Enabled
			? AppConfig.MultiTenancy.RelatedSites.ParentSiteId
			: siteSettings.SiteId;
	}


	/// <summary>
	/// required implementation
	/// </summary>
	/// <param name="userNames">a list of usernames</param>
	/// <param name="roleNames">a list of roles</param>
	public override void AddUsersToRoles(string[] userNames, string[] roleNames)
	{
		var siteSettings = CacheHelper.GetCurrentSiteSettings();

		if (siteSettings != null && userNames != null && roleNames != null)
		{
			var roleSiteId = GetRoleSiteId(siteSettings);

			foreach (var userName in userNames)
			{
				var siteUser = new SiteUser(siteSettings, userName);

				if (siteUser.UserId > -1)
				{
					foreach (var roleName in roleNames)
					{
						var role = new Role(roleSiteId, roleName);

						if (role.RoleId > -1)
						{
							Role.AddUser(
								role.RoleId,
								siteUser.UserId,
								role.RoleGuid,
								siteUser.UserGuid
							);
						}
					}
				}
			}
		}
	}


	/// <summary>
	/// required implementation
	/// </summary>
	/// <param name="roleName">a role name</param>
	public override void CreateRole(string roleName)
	{
		var siteSettings = CacheHelper.GetCurrentSiteSettings();

		if (siteSettings != null && roleName != null && roleName.Length > 0)
		{
			var roleSiteId = GetRoleSiteId(siteSettings);

			if (!Role.Exists(roleSiteId, roleName))
			{
				var role = new Role
				{
					SiteId = roleSiteId,
					SiteGuid = siteSettings.SiteGuid,
					RoleName = roleName
				};

				role.Save();
			}
		}
	}


	/// <summary>
	/// required implementation
	/// </summary>
	/// <param name="roleName">a role</param>
	/// <param name="throwOnPopulatedRole">get upset of users are in a role</param>
	/// <returns></returns>
	public override bool DeleteRole(string roleName, bool throwOnPopulatedRole)
	{
		var siteSettings = CacheHelper.GetCurrentSiteSettings();
		var result = false;

		if (siteSettings != null && roleName != null && roleName.Length > 0)
		{
			var role = new Role(GetRoleSiteId(siteSettings), roleName);

			if (role.RoleId > 0)
			{
				if (throwOnPopulatedRole && role.HasUsers())
				{
					throw new Exception("This role cannot be deleted because it has users.");
				}

				Role.DeleteRole(role.RoleId);

				result = true;
			}
		}

		return result;
	}


	/// <summary>
	/// required implemention
	/// </summary>
	/// <param name="roleName">a role</param>
	/// <param name="usernameToMatch">a username to look for in the role</param>
	/// <returns></returns>
	public override string[] FindUsersInRole(string roleName, string usernameToMatch)
		=> throw new NotImplementedException();


	/// <summary>
	/// required implementation
	/// this should not be used to get data for a dropdown list
	/// because it doesn't have role id or display name
	/// </summary>
	/// <returns></returns>
	public override string[] GetAllRoles()
	{
		var siteSettings = CacheHelper.GetCurrentSiteSettings();

		if (siteSettings != null)
		{
			var roleList = new List<string>();
			using IDataReader reader = Role.GetSiteRoles(GetRoleSiteId(siteSettings));

			while (reader.Read())
			{
				roleList.Add(reader["RoleName"].ToString());
			}

			return roleList.ToArray();
		}

		return [];
	}


	/// <summary>
	/// required implementation
	/// </summary>
	/// <param name="username">a username</param>
	/// <returns>a list of roles</returns>
	public override string[] GetRolesForUser(string userName)
	{
		if (HttpContext.Current == null)
		{
			return [];
		}

		var siteSettings = CacheHelper.GetCurrentSiteSettings();
		var roleCookieName = SiteUtils.GetRoleCookieName(siteSettings);

		if (
			HttpContext.Current.Request.IsAuthenticated &&
			HttpContext.Current.User.Identity.Name == userName &&
			siteSettings != null
		)
		{
			if (
				(!AppConfig.OAuth.Configured || !AppConfig.OAuth.ManageRoles) &&
				CookieHelper.CookieExists(roleCookieName) &&
				!string.IsNullOrWhiteSpace(CookieHelper.GetCookieValue(roleCookieName))
			)
			{
				try
				{
					return GetRolesFromCookie();

					// the below errors are expected if the machine key has been changed and the user already has a role cookie
					// apparently the update for http://weblogs.asp.net/scottgu/archive/2010/09/28/asp-net-security-update-now-available.aspx
					// changed it from throwing a CryptographyException to an HttpException
				}
				catch (CryptographicException)
				{
					return GetRolesAndSetCookieInternal();
				}
				catch (HttpException)
				{
					return GetRolesAndSetCookieInternal();
				}
				catch (NullReferenceException ex)
				{
					// https://www.mojoportal.com/Forums/Thread.aspx?thread=9515&mid=34&pageid=5&ItemID=2&pagenumber=1#post39505
					// not sure what is null here but someone reported it happening using the Amazon silk browser
					// which does some very weird things like caching everything on their own servers 
					// so their servers make the web request and the brwoser gets it from their server
					// its like a strange proxy server
					// then it happened on my own site after applying a windows update
					log.Error("handled exception", ex);

					return GetRolesAndSetCookieInternal();
				}
			}
			else
			{
				return GetRolesAndSetCookieInternal();
			}
		}
		else
		{
			// not current user or not authenticated
			if (siteSettings != null && userName != null && userName.Length > 0)
			{
				return SiteUser.GetRoles(siteSettings, userName);
			}
		}

		return [];
	}


	public static void ResetCurrentUserRolesCookie()
	{
		if (
			HttpContext.Current == null ||
			HttpContext.Current.Request == null ||
			!HttpContext.Current.Request.IsAuthenticated
		)
		{
			return;
		}

		GetRolesAndSetCookieInternal();
	}


	private static string[] GetRolesAndSetCookieInternal()
	{
		var siteSettings = CacheHelper.GetCurrentSiteSettings();

		if (siteSettings == null)
		{
			return [];
		}

		var roleSiteId = GetRoleSiteId(siteSettings);

		var userRoles = Role.GetRolesByUsername(HttpContext.Current.User.Identity.Name, roleSiteId);
		var resultRoles = userRoles.Select(x => x.RoleName);
		var user = new SiteUser(siteSettings, HttpContext.Current.User.Identity.Name);

		if (AppConfig.OAuth.Configured && AppConfig.OAuth.ManageRoles)
		{
			var oidcRoles = GetOidcRoles();

			if (oidcRoles is not null)
			{
				var rolesToRemove = (
					from o in userRoles
					join p in oidcRoles on o.RoleName equals p into t
					from od in t.DefaultIfEmpty()
					where od == null
					select o.RoleName
				).ToList();

				var rolesToAdd = (
					from o in oidcRoles
					join p in userRoles on o equals p.RoleName into t
					from od in t.DefaultIfEmpty()
					where od == null
					select o
				).ToList();

				if (user.UserId > -1 && (rolesToRemove.Any() || rolesToAdd.Any()))
				{
					var siteRoles = Role.GetBySite(roleSiteId);

					foreach (var role in rolesToRemove)
					{
						var _role = userRoles.FirstOrDefault(x => x.RoleName == role);

						if (_role is not null)
						{
							Role.RemoveUser(_role.RoleId, user.UserId);

							resultRoles = resultRoles
								.Where(x => x != role)
								.ToArray();
						}
					}

					foreach (var role in rolesToAdd)
					{
						var _role = siteRoles.FirstOrDefault(x => x.RoleName == role);

						if (_role is not null)
						{
							Role.AddUser(_role.RoleId, user.UserId, _role.RoleGuid, user.UserGuid);
							resultRoles = [.. resultRoles, role];
						}
					}
				}
			}
		}

		if (!AppConfig.OAuth.Configured || !AppConfig.OAuth.ManageRoles)
		{
			var roleCookieName = SiteUtils.GetRoleCookieName(siteSettings);
			var roles = new RoleStringHelper();

			roles.AddRange(resultRoles);

			var roleStr = roles.ToString();

			if (WebConfigSettings.PreEncryptRolesForCookie && user.UserId > -1)
			{
				var salt = GetRoleCookieSalt(user);
				if (!string.IsNullOrWhiteSpace(salt))
				{
					roleStr = SiteUtils.Encrypt(roleStr, salt);
				}
			}

			var ticket = new FormsAuthenticationTicket(
				1,                                      // version
				HttpContext.Current.User.Identity.Name, // user name
				DateTime.Now,                           // issue time
				DateTime.Now.AddHours(1),               // expires every hour
				false,                                  // don't persist cookie
				roleStr                                 // roles
			);

			var cookieStr = FormsAuthentication.Encrypt(ticket);
			var roleCookie = new HttpCookie(roleCookieName, cookieStr)
			{
				//Expires = DateTime.Now.AddMinutes(20),
				HttpOnly = true,
				Path = "/"
			};

			if (SiteUtils.SslIsAvailable() && WebConfigSettings.RequireSslForRoleCookie)
			{
				roleCookie.Secure = true;
			}

			HttpContext.Current.Response.Cookies.Add(roleCookie);
		}

		return resultRoles.ToArray();
	}


	private string[] GetRolesFromCookie()
	{
		var siteSettings = CacheHelper.GetCurrentSiteSettings();
		string[] currentUserRoles = [];

		if (siteSettings == null)
		{
			return currentUserRoles;
		}

		var roleCookieName = SiteUtils.GetRoleCookieName(siteSettings);
		var userRoles = new List<string>();
		var roleCookie = HttpContext.Current.Request.Cookies[roleCookieName];

		if (roleCookie != null)
		{
			var ticket = FormsAuthentication.Decrypt(roleCookie.Value);

			if (null == ticket || ticket.Expired)
			{
				return GetRolesAndSetCookieInternal();
			}

			var roles = ticket.UserData;

			if (WebConfigSettings.PreEncryptRolesForCookie)
			{
				try
				{
					var user = new SiteUser(siteSettings, HttpContext.Current.User.Identity.Name);

					if (user.UserId > -1)
					{
						var salt = GetRoleCookieSalt(user);
						if (string.IsNullOrWhiteSpace(salt))
						{
							return GetRolesAndSetCookieInternal();
						}

						roles = SiteUtils.Decrypt(roles);

						if (!roles.Contains(salt))
						{
							HttpContext.Current.Response.Cookies.Add(new HttpCookie(roleCookieName, string.Empty)
							{
								Expires = DateTime.Now.AddDays(-30),
								Path = "/"
							}); // Adding cookie with same name and expired date removes the cookie from the client

							HttpContext.Current.Response.Redirect("~/Logoff.aspx");

							return [];
						}

						roles = roles.Replace(salt, string.Empty);
					}
				}
				catch (CryptographicException)
				{
					return GetRolesAndSetCookieInternal();
				}
				catch (FormatException)
				{
					return GetRolesAndSetCookieInternal();
				}
			}

			userRoles.AddRange(RoleStringHelper.Parse(roles).Roles);
		}

		return userRoles.ToArray();
	}


	/// <summary>
	/// required implementation
	/// </summary>
	/// <param name="roleName">a role</param>
	/// <returns>a list of users</returns>
	public override string[] GetUsersInRole(string roleName)
	{
		var siteSettings = CacheHelper.GetCurrentSiteSettings();

		if (siteSettings != null)
		{
			var role = new Role(GetRoleSiteId(siteSettings), roleName);

			if (role.RoleId > -1)
			{
				var userList = new List<string>();
				using IDataReader reader = Role.GetRoleMembers(role.RoleId);

				while (reader.Read())
				{
					userList.Add(siteSettings.UseEmailForLogin
						? reader["Email"].ToString()
						: reader["LoginName"].ToString());
				}

				return userList.ToArray();
			}
		}

		return [];
	}


	/// <summary>
	/// required implementation
	/// </summary>
	/// <param name="userName">a username</param>
	/// <param name="roleName">a role</param>
	/// <returns>true or false</returns>
	public override bool IsUserInRole(string userName, string roleName)
	{
		var userRoles = GetRolesForUser(userName);
		var result = false;

		foreach (var role in userRoles)
		{
			if (role == roleName)
			{
				result = true;
			}
		}

		return result;
	}


	/// <summary>
	/// required implementation
	/// </summary>
	/// <param name="userNames">a list of usernames</param>
	/// <param name="roleNames">a list of roles</param>
	public override void RemoveUsersFromRoles(string[] userNames, string[] roleNames)
	{
		var siteSettings = CacheHelper.GetCurrentSiteSettings();

		if (siteSettings != null && userNames != null && roleNames != null)
		{
			var roleSiteId = GetRoleSiteId(siteSettings);

			foreach (string userName in userNames)
			{
				var siteUser = new SiteUser(siteSettings, userName);

				if (siteUser.UserId > 0)
				{
					foreach (var roleName in roleNames)
					{
						var role = new Role(roleSiteId, roleName);

						if (role.RoleId > 0)
						{
							Role.RemoveUser(role.RoleId, siteUser.UserId);
						}
					}
				}
			}
		}
	}


	/// <summary>
	/// required implementation
	/// </summary>
	/// <param name="roleName">a role</param>
	/// <returns>true or false</returns>
	public override bool RoleExists(string roleName)
	{
		var siteSettings = CacheHelper.GetCurrentSiteSettings();
		var result = false;

		if (siteSettings != null && roleName != null && roleName.Length > 0)
		{
			result = Role.Exists(GetRoleSiteId(siteSettings), roleName);
		}

		return result;
	}


	private static IEnumerable<string>? GetOidcRoles()
	{
		var accessToken = Global.OidcService.AccessToken;
		var identityToken = Global.OidcService.IdentityToken;

		var resourceAccessClaim =
			accessToken?.Claims.FirstOrDefault(x => x.Type.Equals("resource_access", StringComparison.OrdinalIgnoreCase))?.Value
			?? identityToken?.Claims.FirstOrDefault(x => x.Type.Equals("resource_access", StringComparison.OrdinalIgnoreCase))?.Value;

		if (resourceAccessClaim is not null)
		{
			var resourceAccess = JsonConvert.DeserializeObject<ResourceAccess>(resourceAccessClaim);

			if (resourceAccess is not null)
			{
				return resourceAccess.TryGetValue(AppConfig.OAuth.ClientId, out var publicClient) && publicClient?.Roles is not null
					? publicClient.Roles
					: [];
			}
		}

		var roleClaims = accessToken?.Claims
			.Where(x => x.Type.Equals("roles", StringComparison.OrdinalIgnoreCase))
			.ToList();

		if (roleClaims is null || roleClaims.Count == 0)
		{
			roleClaims = identityToken?.Claims
				.Where(x => x.Type.Equals("roles", StringComparison.OrdinalIgnoreCase))
				.ToList();
		}

		if (roleClaims is { Count: > 0 })
		{
			var roles = new List<string>();

			foreach (var claim in roleClaims)
			{
				if (string.IsNullOrWhiteSpace(claim.Value))
				{
					continue;
				}

				var trimmed = claim.Value.Trim();
				if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
				{
					var parsed = JsonConvert.DeserializeObject<string[]>(trimmed);
					if (parsed is not null)
					{
						roles.AddRange(parsed);
					}
				}
				else
				{
					roles.Add(claim.Value);
				}
			}

			return roles;
		}

		return null;
	}


	public class ResourceAccess : Dictionary<string, PublicClient>
	{
		public ResourceAccess() : base(StringComparer.OrdinalIgnoreCase) { }
	}

	public class PublicClient
	{
		[JsonProperty("roles")]
		public IEnumerable<string> Roles { get; set; } = [];
	}


	//private string[] GetRolesAndSetCookie()
	//{
	//	return GetRolesAndSetCookieInternal();

	//	var siteSettings = CacheHelper.GetCurrentSiteSettings();
	//	var currentUserRoles = new string[0];
	//	var hostName = WebUtils.GetHostName();

	//	if (siteSettings != null)
	//	{
	//		var roleCookieName = SiteUtils.GetRoleCookieName(siteSettings);
	//		var roleStr = "";

	//		currentUserRoles = SiteUser.GetRoles(siteSettings, HttpContext.Current.User.Identity.Name);

	//		foreach (string role in currentUserRoles)
	//		{
	//			roleStr += role;
	//			roleStr += ";";
	//		}

	//		var ticket = new FormsAuthenticationTicket(
	//			1,                                      // version
	//			HttpContext.Current.User.Identity.Name, // user name
	//			DateTime.Now,                           // issue time
	//			DateTime.Now.AddHours(1),               // expires every hour
	//			false,                                  // don't persist cookie
	//			roleStr                                 // roles
	//		);

	//		var cookieStr = FormsAuthentication.Encrypt(ticket);
	//		var roleCookie = new HttpCookie(roleCookieName, cookieStr)
	//		{
	//			//roleCookie.Expires = DateTime.Now.AddMinutes(20);
	//			HttpOnly = true,
	//			Path = "/"
	//		};

	//		HttpContext.Current.Response.Cookies.Add(roleCookie);
	//	}

	//	return currentUserRoles;
	//}


	//public override string[] GetRolesForUser(string userName)
	//{
	//	if (HttpContext.Current != null)
	//	{
	//		var siteSettings = CacheHelper.GetCurrentSiteSettings();

	//		if (
	//			HttpContext.Current.Request.IsAuthenticated &&
	//			HttpContext.Current.User.Identity.Name == userName
	//		)
	//		{
	//			string[] currentUserRoles;

	//			try
	//			{
	//				if (log.IsDebugEnabled)
	//				{
	//					log.Debug("Decrypting ticket");
	//				}

	//				var ticket = FormsAuthentication.Decrypt(HttpContext.Current.Request.Cookies["portalroles"].Value);
	//				var userRoles = new ArrayList();

	//				foreach (var role in ticket.UserData.Split(';'))
	//				{
	//					userRoles.Add(role);
	//				}

	//				currentUserRoles = (string[])userRoles.ToArray(typeof(string));

	//				return currentUserRoles;
	//			}
	//			catch (Exception ex)
	//			{
	//				if (log.IsDebugEnabled)
	//				{
	//					log.Debug($"Caught {ex}, so creating a new cookie");
	//				}

	//				// Exception occurs if cookie does not exist, or was issued to a different user (eg logging out
	//				// and logging back in as another user).
	//				siteSettings = CacheHelper.GetCurrentSiteSettings();
	//				currentUserRoles = SiteUser.GetRoles(siteSettings, HttpContext.Current.User.Identity.Name);
	//				var roleStr = "";

	//				foreach (var role in currentUserRoles)
	//				{
	//					roleStr += role;
	//					roleStr += ";";
	//				}

	//				var ticket = new FormsAuthenticationTicket(
	//					1,                                      // version
	//					HttpContext.Current.User.Identity.Name, // user name
	//					DateTime.Now,                           // issue time
	//					DateTime.Now.AddHours(1),               // expires every hour
	//					false,                                  // don't persist cookie
	//					roleStr                                 // roles
	//				);

	//				var cookieStr = FormsAuthentication.Encrypt(ticket);
	//				var roleCookie = new HttpCookie("portalroles", cookieStr)
	//				{
	//					Expires = DateTime.Now.AddMinutes(20),
	//					Path = "/"
	//				};

	//				HttpContext.Current.Response.Cookies.Add(roleCookie);

	//				return currentUserRoles;
	//			}
	//		}
	//		else
	//		{
	//			// not current user or not authenticated
	//			if (siteSettings != null && userName != null && userName.Length > 0)
	//			{
	//				return SiteUser.GetRoles(siteSettings, userName);
	//			}
	//		}
	//	}

	//	return [];
	//}
}
