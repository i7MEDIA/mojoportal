using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Web.Configuration;
using System.Web.UI.WebControls;

namespace mojoPortal.Core.Configuration;

public static class AppConfig
{
	public static bool Debug
	{
		get
		{
			var compilationSection = ConfigurationManager.GetSection("system.web/compilation") as CompilationSection;
			return compilationSection is not null && compilationSection.Debug;
		}
	}

	/// <summary>
	/// this can be used to detect a secure request in a proxied environment when the mere presence of a specific server variable indicates a secure connection
	/// for example this can be used with IIS AAR (Application Request Routing Module) where the presence of a server variable named HTTP_X_ARR_SSL indicates a secure request
	/// So you would add this to user.config  <add key="SecureConnectionServerVariableForPresenceCheck" value="HTTP_X_ARR_SSL"/>
	/// This setting is checked in WebHelper.IsSecureRequest();
	/// </summary>
	public static string SecureConnectionServerVariableForPresenceCheck => ConfigHelper.GetStringProperty("SecureConnectionServerVariableForPresenceCheck", string.Empty);

	/// <summary>
	/// use this if you need to check a custom server variable for a specific value to determine a secure request
	/// you must also set the value for SecureConnectionServerVariableSecureValue that corresponds to a secure request
	/// </summary>
	public static string SecureConnectionServerVariableForValueCheck => ConfigHelper.GetStringProperty("SecureConnectionServerVariableForValueCheck", string.Empty);

	public static string SecureConnectionServerVariableSecureValue => ConfigHelper.GetStringProperty("SecureConnectionServerVariableSecureValue", string.Empty);

	public static string StaticFileExtensions =>
		ConfigHelper.GetStringProperty("StaticFileExtensions", ".asf|.asx|.avi|.css|.csv|.doc|.docx|.gif|.htm|.html|.ico|.jpeg|.jpg|.js" +
		"|.json|.less|.m4a|.m4v|.mov|.mp3|.mp4|.mpeg|.mpg|.oga|.ogg|.ogv|.pdf|.png|.pps|.ppt|.pptx|.svg|.tif|.ttf|.txt|.wav|.webm|.webma|.webmv|.webp|.wmv|.woff|.xls|.xlsx|.xml|.zip").ToLower();

	public static string ImageFileExtensions =>
		ConfigHelper.GetStringProperty("ImageFileExtensions", ".gif|.jpg|.jpeg|.png|.svg|.webp");

	public static string AllowedUploadFileExtensions =>
		ConfigHelper.GetStringProperty("AllowedUploadFileExtensions", ".gif|.jpg|.jpeg|.svg|.png|.webp|.wmv|.mp3|.mp4|.tif|.asf|.asx|.avi|.mov|.mpeg|.mpg|.zip|.pdf|.doc|.docx|.xls|.xlsx|.ppt|.pptx|.csv|.txt").ToLower();

	public static string AudioFileExtensions =>
		ConfigHelper.GetStringProperty("AudioFileExtensions", ".wmv|.mp3|.m4a|.m4v|.oga|.webma|.webm|.wav|.asf|.asx").ToLower();

	public static string VideoFileExtensions =>
		ConfigHelper.GetStringProperty("VideoFileExtensions", ".wmv|.mp4|.m4v|.ogv|.webmv|.webm|.avi|.mov|.mpeg|.mpg").ToLower();

	public static string AllowedMediaFileExtensions
	{
		get
		{
			if (ConfigurationManager.AppSettings["AllowedMediaFileExtensions"] != null)
			{
				return ConfigurationManager.AppSettings["AllowedMediaFileExtensions"].ToLower();
			}

			// default value
			return $"{ImageFileExtensions}|{AudioFileExtensions}|{VideoFileExtensions}";
		}
	}

	public static string EditorTemplatesOrder => ConfigHelper.GetStringProperty("EditorTemplatesOrder", "site,skin,system");

	public static string JQueryVersion => ConfigHelper.GetStringProperty("JQueryVersion", "3.6.0");

	public static string JQueryUIVersion => ConfigHelper.GetStringProperty("JQueryUIVersion", "~/Scripts/");

	public static string JQueryBasePath => ConfigHelper.GetStringProperty("JQueryPath", "~/Scripts/");

	public static string GoogleAnalyticsInitScript => ConfigHelper.GetStringProperty("GoogleAnalyticsInitScript", "~/ClientScript/GA4-gtag.js");

	public static string GoogleAnalyticsScript => ConfigHelper.GetStringProperty("GoogleAnalyticsScript", "https://www.googletagmanager.com/gtag/js?id=");

	public static bool EnableUploads => ConfigHelper.GetBoolProperty("EnableUploads", true);

	public static string DefaultAdminUserEmailFormat => ConfigHelper.GetStringProperty("DefaultAdminUserEmailFormat", "admin{0}@admin.com");

	public static string DefaultAdminUsernameFormat => ConfigHelper.GetStringProperty("DefaultAdminUsernameFormat", "admin{0}");

	public static string DefaultAdminPassword => ConfigHelper.GetStringProperty("DefaultAdminPassword", "admin");

	public static string DefaultAdminSecurityQuestion => ConfigHelper.GetStringProperty("DefaultAdminSecurityQuestion", "What is your username?");

	public static string DefaultAdminSecurityAnswer => ConfigHelper.GetStringProperty("DefaultAdminSecurityPassword", "admin");

	public static bool SanitizeQueryStrings => ConfigHelper.GetBoolProperty("SanitizeQueryStrings", true);

	public static string CssHandlerUrlRegEx => ConfigHelper.GetStringProperty("CssHandlerRegEx", """url\((\"|\')?(?<path>(.*?))?(\"|\')?\)""");
	public static string CssHandlerUrlIgnoreRegEx => ConfigHelper.GetStringProperty("CssHandlerUrlIgnoreRegEx", """^(https?://|data:|//)""");
	public static bool CombineCSS => ConfigHelper.GetBoolProperty("CombineCSS", true);

	public static bool CacheCssOnServer => ConfigHelper.GetBoolProperty("CacheCssOnServer", true);

	public static bool CacheCssInBrowser => ConfigHelper.GetBoolProperty("CacheCssInBrowser", true);

	/// <summary>
	/// This can easily show the mojoPortal version to nefarious jerks that could then use it to exploit vulnerabilities in the advertised version
	/// </summary>
	public static bool IncludeVersionInCssUrl => ConfigHelper.GetBoolProperty("IncludeVersionInCssUrl", false);

	public static int CssCacheInDays => ConfigHelper.GetIntProperty("CssCacheInDays", 7);

	public static string LoginLink
	{
		get
		{
			var oldConfigValue = ConfigHelper.GetStringProperty("LoginPageRelativeUrl", null);

			if (!string.IsNullOrEmpty(oldConfigValue))
			{
				return oldConfigValue;
			}

			return ConfigHelper.GetStringProperty("LoginLink", null);
		}
	}


	public static string ExternalLoginCallbackLink => ConfigHelper.GetStringProperty("ExternalLoginCallbackLink", null);


	public static string RegistrationLink
	{
		get
		{
			var oldConfigValue = ConfigHelper.GetStringProperty("CustomRegistrationPage", null);

			if (!string.IsNullOrEmpty(oldConfigValue))
			{
				return oldConfigValue;
			}

			return ConfigHelper.GetStringProperty("RegistrationLink", null);
		}
	}


	public static string LoginRedirectLink
	{
		get
		{
			var oldConfigValue = ConfigHelper.GetStringProperty("PageToRedirectToAfterSignIn", null);

			if (!string.IsNullOrEmpty(oldConfigValue))
			{
				return oldConfigValue;
			}

			return ConfigHelper.GetStringProperty("LoginRedirectLink", null);
		}
	}


	public static string PasswordRecoveryLink => ConfigHelper.GetStringProperty("PasswordRecoveryLink", null);

	public static string LogoutLink => ConfigHelper.GetStringProperty("LogoutLink", null);

	public static MultiTenancy MultiTenancy => new();

	public static OAuthConfiguration OAuth => new();


	#region Sanitization Settings

	public static bool SanitizationEnabled => ConfigHelper.GetBoolProperty("SanitizationEnabled", true);

	/// <summary>
	/// Returns a list of field IDs to exclude from sanitization.
	/// </summary>
	public static List<string> SanitizationFieldExclutions
	{
		get
		{
			List<string> systemItems = [
				"RawScript",
				"txtHeaderContent",
				"txtFooterContent",
				"txtHeaderAdminContent",
				"txtFooterAdminContent",
			];

			var customItemsString = ConfigHelper.GetStringProperty("SanitizationFieldExceptions", string.Empty);
			var customItems = customItemsString.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim());

			return [.. systemItems, .. customItems];
		}
	}

	/// <summary>
	/// Method checks if field is to be excluded from sanitization
	/// </summary>
	/// <param name="fieldId">The control ID of the field.</param>
	/// <returns>Returns true if field is to be excluded from sanitization</returns>
	public static bool IsFieldExcludedFromSanitization(string fieldId) =>
		// StartsWith(x) is included to handle ModuleSettings fields, as they are
		// the ID of the control with the module ID appended to the end.
		SanitizationFieldExclutions.Any(x => fieldId.Equals(x) || fieldId.StartsWith(x));

	#endregion


	#region Types

	public class OAuthConfiguration
	{
		public string Authority => ConfigHelper.GetStringProperty("OAuth:Authority", null);
		public string ClientId => ConfigHelper.GetStringProperty("OAuth:ClientId", null);
		public string ClientSecret => ConfigHelper.GetStringProperty("OAuth:ClientSecret", null);
		public bool ManageRoles => ConfigHelper.GetBoolProperty("OAuth:ManageRoles", true);
		public string Scopes => ConfigHelper.GetStringProperty("OAuth:Scopes", "openid profile email offline_access");
		public bool ValidateIssuer => ConfigHelper.GetBoolProperty("OAuth:ValidateIssuer", true);
		public bool ValidateEndpoints => ConfigHelper.GetBoolProperty("OAuth:ValidateEndpoints", false);

		public bool Configured =>
			!string.IsNullOrWhiteSpace(Authority) &&
			!string.IsNullOrWhiteSpace(ClientId) &&
			!string.IsNullOrWhiteSpace(ClientSecret);
	}

	#endregion


	public static string MSSQLConnectionString = GetConnectionString("MSSQLConnectionString", "MSSQLWriteConnectionString");
	public static string PGSQLConnectionString = GetConnectionString("PostgreSQLConnectionString", "PostgreSQLWriteConnectionString");
	public static string MySQLConnectionString = GetConnectionString("MySqlConnectionString", "MySqlWriteConnectionString");

	private static string GetConnectionString(string readString, string writeString)
	{
		var connectionStringSection = ConfigurationManager.AppSettings["UseConnectionStringSection"];
		string connectionString;

		if (
			connectionStringSection is not null &&
			connectionStringSection == "true")
		{
			if (ConfigurationManager.ConnectionStrings[writeString] is not null)
			{
				connectionString = ConfigurationManager.ConnectionStrings[writeString].ConnectionString;
			}
			else
			{
				connectionString = ConfigurationManager.ConnectionStrings[readString].ConnectionString;
			}
		}
		else
		{
			if (ConfigurationManager.AppSettings[writeString] is not null)
			{
				connectionString = ConfigurationManager.AppSettings[writeString];
			}
			else
			{
				connectionString = ConfigurationManager.AppSettings[readString];
			}
		}

		return connectionString;
	}
}
