using UnityEngine;

public static class RFOptHooks
{
	private static bool suppress = true;

	public static bool Suppress => suppress;

	public static void Configure(bool suppressDebugOutput)
	{
		suppress = suppressDebugOutput;
	}

	public static void NoOpDrawRay(Vector3 start, Vector3 dir)
	{
		if (!suppress)
		{
			Debug.DrawRay(start, dir);
		}
	}

	public static void NoOpDrawRay(Vector3 start, Vector3 dir, Color color)
	{
		if (!suppress)
		{
			Debug.DrawRay(start, dir, color);
		}
	}

	public static void NoOpDrawRay(Vector3 start, Vector3 dir, Color color, float duration)
	{
		if (!suppress)
		{
			Debug.DrawRay(start, dir, color, duration);
		}
	}

	public static void NoOpDrawLine(Vector3 start, Vector3 end)
	{
		if (!suppress)
		{
			Debug.DrawLine(start, end);
		}
	}

	public static void NoOpDrawLine(Vector3 start, Vector3 end, Color color)
	{
		if (!suppress)
		{
			Debug.DrawLine(start, end, color);
		}
	}

	public static void NoOpDrawLine(Vector3 start, Vector3 end, Color color, float duration)
	{
		if (!suppress)
		{
			Debug.DrawLine(start, end, color, duration);
		}
	}

	public static void NoOpLog(object message)
	{
		if (!suppress)
		{
			Debug.Log(message);
		}
	}

	public static void NoOpLog(object message, Object context)
	{
		if (!suppress)
		{
			Debug.Log(message, context);
		}
	}
}
