#nullable enable
using IdentityModel.Client;
using Microsoft.IdentityModel.Tokens;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

namespace mojoPortal.Web.Security;
public class JsonWebKeyCache
{
	private static readonly HttpClient _httpClient = new();
	private Dictionary<string, JsonWebKey> _Keys = [];
	private DiscoveryCache _discoveryCache;

	public JsonWebKeyCache(DiscoveryCache? discoveryCache = null)
	{
		_discoveryCache = discoveryCache ?? new DiscoveryCache(
			AppConfig.OAuth.Authority,
			new DiscoveryPolicy
			{
				ValidateIssuerName = AppConfig.OAuth.ValidateIssuer,
				ValidateEndpoints = AppConfig.OAuth.ValidateEndpoints,
			}
		);
	}

	public IEnumerable<JsonWebKey> Keys => _Keys.Select(x => x.Value);


	public async Task VerifyCache(string kid)
	{
		if (_Keys.ContainsKey(kid))
		{
			return;
		}

		_Keys = (await GetJsonWebKeys()).ToDictionary(x => x.Kid);
	}


	private async Task<IEnumerable<JsonWebKey>> GetJsonWebKeys()
	{
		var disco = await _discoveryCache.GetAsync();

		if (disco.IsError || string.IsNullOrWhiteSpace(disco.JwksUri))
		{
			return [];
		}

		var webKeySet = await _httpClient.GetJsonWebKeySetAsync(disco.JwksUri);

		return webKeySet?.KeySet?.Keys.Select(k => k.ToJsonWebKey()) ?? [];
	}
}
