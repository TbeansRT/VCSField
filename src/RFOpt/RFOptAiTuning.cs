using UnityEngine;

public static class RFOptAiTuning
{
	private static bool turnEnabled;

	private static float turnSpeed = 90f;

	public static bool TurnEnabled => turnEnabled;

	public static float TurnSpeed => turnSpeed;

	public static void Configure(bool enableTurn, float degreesPerSecond)
	{
		turnEnabled = enableTurn;
		turnSpeed = Mathf.Clamp(degreesPerSecond, 0f, 720f);
	}
}
