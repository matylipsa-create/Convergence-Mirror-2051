using System;

namespace ConquerOfDarkness;

public sealed class FaultInjectedException : Exception
{
	public FaultInjectedException(string context)
		: base($"Fault injected in {context}")
	{
	}
}

public static class FaultInjection
{
	public static bool Enabled { get; set; }
	public static string TargetSystem { get; set; } = string.Empty;

	public static void MaybeThrow(string context)
	{
		if (Enabled && string.Equals(context, TargetSystem, StringComparison.Ordinal))
		{
			throw new FaultInjectedException(context);
		}
	}
}
