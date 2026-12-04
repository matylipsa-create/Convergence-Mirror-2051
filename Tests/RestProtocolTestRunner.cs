using System;
using ConquerOfDarkness;
using Convergence.Binders;
using Convergence.Core;
using Godot;

namespace ConquerOfDarkness;

public partial class RestProtocolTestRunner : Node
{
	private int _failures;
	private RestProtocolAgent? _agent;

	public override void _Ready()
	{
		RunTest("Offline state and five decision booleans", TestFiveDecisionBooleans);
		RunTest("Inclusive 60 percent threshold", TestInclusiveBiasThreshold);
		RunTest("C, D, and F transport rules", TestTransportRules);
		RunTest("Deterministic C then D then F tie-break", TestBiasTieBreak);
		RunTest("Outbox retains unacknowledged REST/P2P batches", TestOutboxRetry);
		RunTest("Retry backoff is bounded and deterministic", TestRetryBackoff);
		RunTest("Outbox capacity and payload validation", TestOutboxBounds);
		RunTest("P2P protocol message validation", TestP2PMessageValidation);
		RunTest("Agent remains queued while both transports are offline", TestAgentOfflineQueue);

		GD.Print($"REST protocol tests: {9 - _failures}/9 passed.");
		GetTree().Quit(_failures == 0 ? 0 : 1);
	}

	private void TestFiveDecisionBooleans()
	{
		RestProtocolDecision decision = Evaluate(
			false, false, false, true, true, false, default);
		Assert(
			!decision.IsRestEndpointConfigured &&
			!decision.IsRestRequestPending &&
			!decision.IsP2PTransportAvailable &&
			decision.IsOfflineQueuePending &&
			!decision.IsBiasThresholdMet,
			"Decision booleans did not reflect the offline state.");
		Assert(
			decision.SelectedBranch == RestProtocolBranch.C &&
			decision.AppliedRule == RestProtocolRule.KeepOffline,
			"Offline messages were not retained locally.");
	}

	private void TestInclusiveBiasThreshold()
	{
		RestProtocolBiasSnapshot bias = new(3, 2, 0, 0, 0, 0);
		RestProtocolDecision decision = Evaluate(
			false, false, false, false, true, false, bias);
		Assert(decision.IsBiasThresholdMet, "A/(A+B) == 0.60 was not accepted.");
		Assert(
			Math.Abs(decision.BiasShare - 0.60) < 0.000001,
			$"Expected 0.60 share, got {decision.BiasShare}.");
		Assert(
			decision.SelectedBranch == RestProtocolBranch.C,
			"The qualifying C bias did not select branch C.");

		RestProtocolDecision belowThreshold = Evaluate(
			false, false, false, false, true, false, new RestProtocolBiasSnapshot(2, 2, 0, 0, 0, 0));
		Assert(!belowThreshold.IsBiasThresholdMet, "A 50 percent bias crossed the threshold.");
	}

	private void TestTransportRules()
	{
		RestProtocolDecision rest = Evaluate(
			true, false, false, true, true, false, default);
		Assert(
			rest.SelectedBranch == RestProtocolBranch.C &&
			rest.AppliedRule == RestProtocolRule.RestBatchDelivery,
			"Configured REST delivery did not select C.");

		RestProtocolDecision peer = Evaluate(
			true, false, true, true, true, false, default);
		Assert(
			peer.SelectedBranch == RestProtocolBranch.D &&
			peer.AppliedRule == RestProtocolRule.PeerBatchDelivery,
			"Available P2P transport did not select D.");

		RestProtocolDecision inFlight = Evaluate(
			true, true, true, true, true, false, default);
		Assert(
			inFlight.SelectedBranch == RestProtocolBranch.C &&
			inFlight.AppliedRule == RestProtocolRule.RestBatchDelivery,
			"An in-flight REST batch was incorrectly reclassified as P2P.");

		RestProtocolDecision backoff = Evaluate(
			true, false, false, true, true, true, default);
		Assert(
			backoff.SelectedBranch == RestProtocolBranch.F &&
			backoff.AppliedRule == RestProtocolRule.DeferForBackoff,
			"REST backoff did not defer through F.");

		RestProtocolDecision invalid = Evaluate(
			true, false, true, true, false, false, default);
		Assert(
			invalid.SelectedBranch == RestProtocolBranch.F &&
			invalid.AppliedRule == RestProtocolRule.RejectInvalidPayload,
			"Invalid payload was not rejected through F.");
	}

	private void TestBiasTieBreak()
	{
		RestProtocolBiasSnapshot equalMargins = new(3, 2, 3, 2, 3, 2);
		RestProtocolDecision decision = Evaluate(
			false, false, false, false, true, false, equalMargins);
		Assert(
			decision.IsBiasThresholdMet &&
			decision.BiasWinner == RestProtocolBranch.C &&
			decision.SelectedBranch == RestProtocolBranch.C,
			"Equal qualified margins did not resolve C > D > F.");
	}

	private void TestOutboxRetry()
	{
		RestProtocolOutbox outbox = new();
		for (int index = 0; index < 5; index++)
			Assert(outbox.TryEnqueue($"{{\"index\":{index}}}", out _), "Valid message enqueue failed.");

		Assert(outbox.TryBuildBatch(out string firstBatch, out int firstCount), "Batch creation failed.");
		Assert(firstCount == RestProtocolRules.MaximumBatchMessages, "Batch size exceeded or missed its cap.");
		Assert(RestProtocolRules.IsValidTransportBatch(firstBatch), "Generated batch is invalid.");

		Assert(outbox.TryBuildBatch(out string retryBatch, out int retryCount), "Unacknowledged batch was lost.");
		Assert(
			retryCount == firstCount && retryBatch == firstBatch,
			"Retry did not preserve the exact batch until transport acceptance.");

		Assert(outbox.Acknowledge(firstCount), "Acknowledging accepted batch failed.");
		Assert(outbox.Count == 1, "Acknowledgement removed the wrong number of queued messages.");
		Assert(outbox.TryBuildBatch(out _, out int remainingCount) && remainingCount == 1,
			"Message after the acknowledged batch was not preserved.");
	}

	private void TestOutboxBounds()
	{
		RestProtocolOutbox outbox = new();
		Assert(!outbox.TryEnqueue("{broken", out string invalidError), "Malformed JSON was queued.");
		Assert(invalidError == "payload_malformed", $"Unexpected validation result: {invalidError}.");

		for (int index = 0; index < RestProtocolOutbox.Capacity; index++)
			Assert(outbox.TryEnqueue("{\"ok\":true}", out _), "Queue filled before capacity.");
		Assert(!outbox.TryEnqueue("{\"overflow\":true}", out string fullError),
			"Queue accepted a message beyond capacity.");
		Assert(fullError == "offline_queue_full", "Queue overflow was not reported.");
		Assert(outbox.Count == RestProtocolOutbox.Capacity, "Queue count exceeded its fixed capacity.");
	}

	private void TestRetryBackoff()
	{
		float[] expected = { 1.0f, 2.0f, 4.0f, 8.0f, 16.0f, 30.0f, 30.0f };
		for (int index = 0; index < expected.Length; index++)
		{
			float actual = RestProtocolRules.GetRetryDelaySeconds(index + 1);
			Assert(
				Math.Abs(actual - expected[index]) < 0.0001f,
				$"Retry {index + 1} expected {expected[index]}, got {actual}.");
		}
	}

	private void TestP2PMessageValidation()
	{
		string validBatch = "{\"protocol\":\"convergence.rest.v1\",\"messages\":[{\"x\":1}]}";
		Assert(P2PNetworkManager.IsValidProtocolMessageJson(validBatch), "Valid JSON object was rejected by P2P.");
		Assert(!P2PNetworkManager.IsValidProtocolMessageJson("[1,2]"), "P2P accepted a non-object root.");
		Assert(!P2PNetworkManager.IsValidProtocolMessageJson("{broken"), "P2P accepted malformed JSON.");
		Assert(RestProtocolRules.IsValidTransportBatch(validBatch), "Valid REST batch was rejected.");
		Assert(
			!RestProtocolRules.IsValidTransportBatch(
				"{\"protocol\":\"convergence.rest.v1\",\"messages\":[1]}"),
			"Batch accepted a non-object message.");
	}

	private void TestAgentOfflineQueue()
	{
		_agent = new RestProtocolAgent { Name = "RestProtocolAgentTest" };
		AddChild(_agent);
		_agent.InitializeSynapse();
		Assert(_agent.TryQueueMessage("{\"event\":\"offline\"}"), "Agent rejected a valid offline message.");
		_agent.SynapseProcess(0.1, new GlobalTelemetry());
		Assert(_agent.PendingMessageCount == 1, "Agent dropped a message without REST or P2P.");
		Assert(
			_agent.CurrentDecision.SelectedBranch == RestProtocolBranch.C &&
			_agent.CurrentDecision.AppliedRule == RestProtocolRule.KeepOffline,
			"Agent did not remain in the offline-first C branch.");
		_agent.ShutdownSynapse();
		_agent.QueueFree();
		_agent = null;
	}

	private static RestProtocolDecision Evaluate(
		bool endpointConfigured,
		bool requestPending,
		bool p2pAvailable,
		bool queuePending,
		bool payloadValid,
		bool backoffActive,
		in RestProtocolBiasSnapshot bias)
	{
		return RestProtocolRules.Evaluate(
			endpointConfigured,
			requestPending,
			p2pAvailable,
			queuePending,
			payloadValid,
			backoffActive,
			bias);
	}

	private void RunTest(string name, Action test)
	{
		try
		{
			test();
			GD.Print($"PASS: {name}");
		}
		catch (Exception exception)
		{
			_failures++;
			GD.PushError($"FAIL: {name}: {exception.Message}");
		}
	}

	private static void Assert(bool condition, string message)
	{
		if (!condition)
			throw new InvalidOperationException(message);
	}
}
