#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace mojoPortal.Core.Helpers;

public class RoleStringHelper
{
	private const char DELIMTER = ';';
	private readonly HashSet<string> _roles;

	public RoleStringHelper(string? rolesString = null)
	{
		_roles = (rolesString ?? string.Empty)
			.Split([DELIMTER], StringSplitOptions.RemoveEmptyEntries)
			.Select(x => x.Trim())
			.Where(x => !string.IsNullOrWhiteSpace(x))
			.ToHashSet(StringComparer.OrdinalIgnoreCase);
	}


	public static RoleStringHelper Parse(string? rolesString = null)
	{
		return new RoleStringHelper(rolesString);
	}


	public IReadOnlyList<string> Roles => _roles.ToList();


	public bool Add(string role)
	{
		if (string.IsNullOrWhiteSpace(role))
		{
			throw new ArgumentException($"{nameof(role)} cannot be null or empty string.", nameof(role));
		}

		return _roles.Add(role.Trim());
	}


	public void AddRange(IEnumerable<string> roles)
	{
		foreach (string role in roles)
		{
			if (!string.IsNullOrWhiteSpace(role))
			{
				_roles.Add(role.Trim());
			}
		}
	}


	public bool Remove(string role)
	{
		if (string.IsNullOrWhiteSpace(role))
		{
			throw new ArgumentException($"{nameof(role)} cannot be null or empty string.", nameof(role));
		}

		return _roles.Remove(role.Trim());
	}


	public bool Contains(string? role)
	{
		if (role is null || string.IsNullOrWhiteSpace(role))
		{
			return false;
		}

		return _roles.Contains(role.Trim());
	}


	public bool IsOnlyRole(string role) =>
		role is not null && !string.IsNullOrWhiteSpace(role) && _roles.Count == 1 && _roles.Contains(role.Trim());


	public override string ToString()
	{
		return string.Join(DELIMTER.ToString(), _roles) + DELIMTER;
	}
}
