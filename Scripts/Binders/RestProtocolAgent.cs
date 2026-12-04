using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ConquerOfDarkness;
using Convergence.Core;
using Godot;

namespace Convergence.Binders;

public enum RestProtocolBranch : byte
{
	None,
	C,
	D,
	F
}

public enum RestProtocolRule : byte
{
	None,
	RejectInvalidPayload,
	PeerBatchDelivery,
	RestBatchDelivery,
	DeferForBackoff,
	KeepOffline,
	BiasDominanceTieBreak,
	Idle
}

public readonly record struct RestProtocolBiasSnapshot(
	long BranchCA,
	long BranchCB,
	long BranchDA,
	long BranchDB,
	long BranchFA,
	long BranchFB);

public readonly record struct RestProtocolDecision(
	bool IsRestEndpointConfigured,
	bool IsRestRequestPending,
	bool IsP2PTransportAvailable,
	bool IsOfflineQueuePending,
	bool IsBiasThresholdMet,
	RestProtocolBranch SelectedBranch,
	RestProtocolRule AppliedRule,
	RestProtocolBranch BiasWinner,
	double BiasShare,
	double BiasMargin);

public static class RestProtocolRules
{
	public const double BiasThreshold = 0.60;
	public const int MaximumPayloadBytes = 8 * 1024;
	public const int MaximumBatchBytes = 64 * 1024;
	public const int MaximumBatchMessages = 4;
	public const int MaximumJsonDepth = 16;
	public const string ProtocolName = "convergence.rest.v1";
	public const float InitialRetryDelaySeconds = 1.0f;
	public const float MaximumRetryDelaySeconds = 30.0f;
	public const int MaximumRetryAttempts = 6;

	public static float GetRetryDelaySeconds(int attempt)
	{
		if (attempt <= 0)
			throw new ArgumentOutOfRangeException(nameof(attempt));

		int boundedAttempt = Math.Min(attempt, MaximumRetryAttempts);
		float backoff = InitialRetryDelaySeconds * (1 << (boundedAttempt - 1));
		return Math.Min(backoff, MaximumRetryDelaySeconds);
	}

	public static RestProtocolDecision Evaluate(
		bool isRestEndpointConfigured,
		bool isRestRequestPending,
		bool isP2PTransportAvailable,
		bool isOfflineQueuePending,
		bool isPayloadValid,
		bool isRestBackoffActive,
		in RestProtocolBiasSnapshot bias)
	{
		ValidateBias(bias);
		BiasScore winner = default;
		SelectGreaterMargin(GetBias(bias.BranchCA, bias.BranchCB, RestProtocolBranch.C), ref winner);
		SelectGreaterMargin(GetBias(bias.BranchDA, bias.BranchDB, RestProtocolBranch.D), ref winner);
		SelectGreaterMargin(GetBias(bias.BranchFA, bias.BranchFB, RestProtocolBranch.F), ref winner);

		RestProtocolBranch branch;
		RestProtocolRule rule;
		if (!isPayloadValid)
		{
			branch = RestProtocolBranch.F;
			rule = RestProtocolRule.RejectInvalidPayload;
		}
		else if (isOfflineQueuePending && isRestRequestPending)
		{
			branch = RestProtocolBranch.C;
			rule = RestProtocolRule.RestBatchDelivery;
		}
		else if (isOfflineQueuePending && isP2PTransportAvailable)
		{
			branch = RestProtocolBranch.D;
			rule = RestProtocolRule.PeerBatchDelivery;
		}
		else if (isOfflineQueuePending && isRestEndpointConfigured && isRestBackoffActive)
		{
			branch = RestProtocolBranch.F;
			rule = RestProtocolRule.DeferForBackoff;
		}
		else if (isOfflineQueuePending && isRestEndpointConfigured)
		{
			branch = RestProtocolBranch.C;
			rule = RestProtocolRule.RestBatchDelivery;
		}
		else if (isOfflineQueuePending)
		{
			branch = RestProtocolBranch.C;
			rule = RestProtocolRule.KeepOffline;
		}
		else if (winner.IsQualified)
		{
			branch = winner.Branch;
			rule = RestProtocolRule.BiasDominanceTieBreak;
		}
		else
		{
			branch = RestProtocolBranch.C;
			rule = RestProtocolRule.Idle;
		}

		return new RestProtocolDecision(
			isRestEndpointConfigured,
			isRestRequestPending,
			isP2PTransportAvailable,
			isOfflineQueuePending,
			winner.IsQualified,
			branch,
			rule,
			winner.IsQualified ? winner.Branch : RestProtocolBranch.None,
			winner.IsQualified ? winner.Share : 0.0,
			winner.IsQualified ? winner.Margin : double.NegativeInfinity);
	}

	public static bool TryValidateMessage(string? json, out string error)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			error = "payload_empty";
			return false;
		}

		if (Encoding.UTF8.GetByteCount(json) > MaximumPayloadBytes)
		{
			error = "payload_too_large";
			return false;
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(
				json,
				new JsonDocumentOptions
				{
					AllowTrailingCommas = false,
					CommentHandling = JsonCommentHandling.Disallow,
					MaxDepth = MaximumJsonDepth
				});
			if (document.RootElement.ValueKind != JsonValueKind.Object)
			{
				error = "payload_root_not_object";
				return false;
			}
		}
		catch (JsonException)
		{
			error = "payload_malformed";
			return false;
		}

		error = string.Empty;
		return true;
	}

	public static bool IsValidTransportBatch(string? json)
	{
		if (string.IsNullOrWhiteSpace(json) ||
			Encoding.UTF8.GetByteCount(json) > MaximumBatchBytes)
		{
			return false;
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(
				json,
				new JsonDocumentOptions { MaxDepth = MaximumJsonDepth });
			JsonElement root = document.RootElement;
			return root.ValueKind == JsonValueKind.Object &&
				root.TryGetProperty("protocol", out JsonElement protocol) &&
				protocol.ValueKind == JsonValueKind.String &&
				protocol.GetString() == ProtocolName &&
				root.TryGetProperty("messages", out JsonElement messages) &&
				messages.ValueKind == JsonValueKind.Array &&
				messages.GetArrayLength() is > 0 and <= MaximumBatchMessages &&
				AreMessagesObjects(messages);
		}
		catch (JsonException)
		{
			return false;
		}
	}

	private static bool AreMessagesObjects(JsonElement messages)
	{
		foreach (JsonElement message in messages.EnumerateArray())
		{
			if (message.ValueKind != JsonValueKind.Object)
				return false;
		}

		return true;
	}

	private static void ValidateBias(in RestProtocolBiasSnapshot bias)
	{
		if (bias.BranchCA < 0 || bias.BranchCB < 0 ||
			bias.BranchDA < 0 || bias.BranchDB < 0 ||
			bias.BranchFA < 0 || bias.BranchFB < 0)
		{
			throw new ArgumentOutOfRangeException(nameof(bias));
		}
	}

	private static BiasScore GetBias(long a, long b, RestProtocolBranch branch)
	{
		double total = (double)a + b;
		if (total == 0.0)
			return default;

		double share = a / total;
		double margin = share - BiasThreshold;
		return new BiasScore(branch, share, margin, margin >= 0.0);
	}

	private static void SelectGreaterMargin(BiasScore candidate, ref BiasScore winner)
	{
		if (candidate.IsQualified &&
			(!winner.IsQualified || candidate.Margin > winner.Margin))
		{
			winner = candidate;
		}
	}

	private readonly record struct BiasScore(
		RestProtocolBranch Branch,
		double Share,
		double Margin,
		bool IsQualified);
}

public sealed class RestProtocolOutbox
{
	public const int Capacity = 16;

	private readonly string?[] _messages = new string[Capacity];
	private int _readIndex;
	private int _writeIndex;
	private int _count;

	public int Count => _count;

	public bool TryEnqueue(string? json, out string error)
	{
		if (!RestProtocolRules.TryValidateMessage(json, out error))
			return false;
		if (_count == Capacity)
		{
			error = "offline_queue_full";
			return false;
		}

		_messages[_writeIndex] = json;
		_writeIndex = (_writeIndex + 1) % Capacity;
		_count++;
		return true;
	}

	public bool TryBuildBatch(out string batchJson, out int messageCount)
	{
		if (_count == 0)
		{
			batchJson = string.Empty;
			messageCount = 0;
			return false;
		}

		StringBuilder builder = new(256);
		builder.Append("{\"protocol\":\"");
		builder.Append(RestProtocolRules.ProtocolName);
		builder.Append("\",\"messages\":[");
		int batchBytes = Encoding.UTF8.GetByteCount(builder.ToString());
		messageCount = 0;
		int maxCount = Math.Min(_count, RestProtocolRules.MaximumBatchMessages);
		for (int offset = 0; offset < maxCount; offset++)
		{
			string message = _messages[(_readIndex + offset) % Capacity]
				?? throw new InvalidOperationException("Outbox contains an empty message.");
			int additionalBytes = Encoding.UTF8.GetByteCount(message) + (messageCount == 0 ? 0 : 1);
			if (batchBytes + additionalBytes + 2 > RestProtocolRules.MaximumBatchBytes)
			{
				break;
			}

			if (messageCount > 0)
				builder.Append(',');
			builder.Append(message);
			messageCount++;
			batchBytes += additionalBytes;
		}

		if (messageCount == 0)
		{
			batchJson = string.Empty;
			return false;
		}

		builder.Append("]}");
		batchJson = builder.ToString();
		if (Encoding.UTF8.GetByteCount(batchJson) > RestProtocolRules.MaximumBatchBytes)
		{
			batchJson = string.Empty;
			messageCount = 0;
			return false;
		}

		return true;
	}

	public bool Acknowledge(int messageCount)
	{
		if (messageCount <= 0 || messageCount > _count)
			return false;

		for (int i = 0; i < messageCount; i++)
		{
			_messages[_readIndex] = null;
			_readIndex = (_readIndex + 1) % Capacity;
			_count--;
		}

		return true;
	}
}

public partial class RestProtocolAgent : Node, ISynapseAgent
{
	private static readonly System.Net.Http.HttpClient RestHttpClient = new(
		new HttpClientHandler { AllowAutoRedirect = false })
	{
		Timeout = Timeout.InfiniteTimeSpan
	};
	private const float RequestTimeoutSeconds = 8.0f;
	private readonly RestProtocolOutbox _outbox = new();
	private readonly long[] _biasCounts = new long[6];
	private string _restEndpoint = string.Empty;
	private bool _restEndpointConfigured;
	private bool _restRequestPending;
	private int _pendingBatchCount;
	private int _retryAttempt;
	private float _retryRemainingSeconds;
	private float _sessionTimeSeconds;
	private bool _hasNotified;
	private bool _isShuttingDown;
	private Task<RestPostResult>? _restTask;
	private CancellationTokenSource? _restCancellation;
	private P2PNetworkManager? _networkManager;

	public string AgentName => "Rest_Protocol_Synapse";
	public AgentBias Bias => AgentBias.Network;
	public bool IsActive { get; set; } = true;
	public const float TwoHoursInSeconds = 7200.0f;
	public const int OfflineQueueCapacity = RestProtocolOutbox.Capacity;

	[Export]
	public string RestEndpoint
	{
		get => _restEndpoint;
		set
		{
			_restEndpoint = value?.Trim() ?? string.Empty;
			_restEndpointConfigured = Uri.TryCreate(
					_restEndpoint,
					UriKind.Absolute,
					out Uri? endpoint) &&
				(endpoint.Scheme == Uri.UriSchemeHttp || endpoint.Scheme == Uri.UriSchemeHttps) &&
				endpoint.UserInfo.Length == 0;
			ReevaluateDecision();
		}
	}

	public bool IsRestEndpointConfigured => _restEndpointConfigured;
	public bool IsRestRequestPending => _restRequestPending;
	public bool IsP2PTransportAvailable =>
		_networkManager is not null &&
		GodotObject.IsInstanceValid(_networkManager) &&
		_networkManager.IsProtocolTransportReady;
	public bool IsOfflineQueuePending => _outbox.Count > 0;
	public bool IsBiasThresholdMet => CurrentDecision.IsBiasThresholdMet;
	public int PendingMessageCount => _outbox.Count;
	public string LastTransportError { get; private set; } = string.Empty;
	public RestProtocolDecision CurrentDecision { get; private set; }

	public void InitializeSynapse()
	{
		_isShuttingDown = false;
		UpdateNetworkBinding();
		ReevaluateDecision();
		GD.Print($"[{AgentName}] Inicializado. Transporte REST/P2P offline-first listo.");
	}

	public void SynapseProcess(double delta, GlobalTelemetry telemetry)
	{
		float elapsed = (float)Math.Max(0.0, delta);
		_sessionTimeSeconds += elapsed;
		if (_sessionTimeSeconds >= TwoHoursInSeconds && !_hasNotified)
		{
			_hasNotified = true;
			GD.Print($"[{AgentName}] SUSURRO DE AEGIS: 'Portador, tu biología requiere mantenimiento. Descansa.'");
		}

		UpdateNetworkBinding();
		CompleteRestRequestIfReady();
		if (_retryRemainingSeconds > 0.0f)
			_retryRemainingSeconds = Math.Max(0.0f, _retryRemainingSeconds - elapsed);

		ReevaluateDecision();
		if (_isShuttingDown || _outbox.Count == 0 || _restTask is not null ||
			_restRequestPending ||
			_retryRemainingSeconds > 0.0f)
		{
			return;
		}

		if (!_outbox.TryBuildBatch(out string batchJson, out int batchCount))
			return;

		if (IsP2PTransportAvailable)
		{
			Error result = _networkManager!.SendProtocolMessageJson(batchJson);
			if (result == Error.Ok)
			{
				_outbox.Acknowledge(batchCount);
				RecordBiasSample(RestProtocolBranch.D, favorsA: true);
				_retryAttempt = 0;
				LastTransportError = string.Empty;
			}
			else
			{
				LastTransportError = $"p2p_send_failed:{result}";
				RecordBiasSample(RestProtocolBranch.D, favorsA: false);
				ScheduleRetry();
			}

			ReevaluateDecision();
			PublishDecision();
			return;
		}

		if (!_restEndpointConfigured)
		{
			ReevaluateDecision();
			return;
		}

		_pendingBatchCount = batchCount;
		_restRequestPending = true;
		_restCancellation = new CancellationTokenSource();
		_restCancellation.CancelAfter(TimeSpan.FromSeconds(RequestTimeoutSeconds));
		_restTask = PostBatchAsync(
			_restEndpoint,
			batchJson,
			_restCancellation.Token);
		RecordBiasSample(RestProtocolBranch.C, favorsA: true);
		ReevaluateDecision();
		PublishDecision();
	}

	public bool TryQueueMessage(string? payloadJson)
	{
		if (!_outbox.TryEnqueue(payloadJson, out string error))
		{
			LastTransportError = error;
			RecordBiasSample(RestProtocolBranch.F, favorsA: false);
			ReevaluateDecision();
			PublishDecision();
			return false;
		}

		LastTransportError = string.Empty;
		RecordBiasSample(RestProtocolBranch.C, favorsA: true);
		ReevaluateDecision();
		PublishDecision();
		return true;
	}

	public void RecordBiasSample(RestProtocolBranch branch, bool favorsA)
	{
		int index = branch switch
		{
			RestProtocolBranch.C => 0,
			RestProtocolBranch.D => 2,
			RestProtocolBranch.F => 4,
			_ => throw new ArgumentOutOfRangeException(nameof(branch))
		};

		ref long count = ref _biasCounts[index + (favorsA ? 0 : 1)];
		if (count < long.MaxValue)
			count++;
		ReevaluateDecision();
	}

	public void ShutdownSynapse()
	{
		_isShuttingDown = true;
		if (_networkManager is not null && GodotObject.IsInstanceValid(_networkManager))
			_networkManager.ProtocolMessageReceived -= OnProtocolMessageReceived;
		_networkManager = null;

		if (_restRequestPending)
			_restCancellation?.Cancel();
		_restRequestPending = false;
		_pendingBatchCount = 0;
		GD.Print($"[{AgentName}] Desconectado.");
	}

	private void UpdateNetworkBinding()
	{
		P2PNetworkManager? current = P2PNetworkManager.Instance;
		if (ReferenceEquals(current, _networkManager))
			return;

		if (_networkManager is not null && GodotObject.IsInstanceValid(_networkManager))
			_networkManager.ProtocolMessageReceived -= OnProtocolMessageReceived;

		_networkManager = current is not null && GodotObject.IsInstanceValid(current)
			? current
			: null;
		if (_networkManager is not null)
			_networkManager.ProtocolMessageReceived += OnProtocolMessageReceived;
	}

	private void OnProtocolMessageReceived(string payloadJson, long senderPeerId)
	{
		if (!RestProtocolRules.IsValidTransportBatch(payloadJson))
		{
			GD.PushWarning($"[{AgentName}] Rejected malformed P2P protocol batch from peer {senderPeerId}.");
			return;
		}

		Orchestrator? orchestrator = Orchestrator.Instance;
		if (orchestrator is null || !GodotObject.IsInstanceValid(orchestrator))
			return;

		orchestrator.RaiseGameEvent(
			new StringName("network.rest_protocol_received"),
			new Godot.Collections.Dictionary
			{
				["sender_peer_id"] = senderPeerId,
				["payload_json"] = payloadJson
			});
	}

	private void CompleteRestRequestIfReady()
	{
		if (_restTask is null || !_restTask.IsCompleted)
			return;

		RestPostResult result = _restTask.GetAwaiter().GetResult();
		if (result.Succeeded)
		{
			_outbox.Acknowledge(_pendingBatchCount);
			_retryAttempt = 0;
			_retryRemainingSeconds = 0.0f;
			LastTransportError = string.Empty;
			RecordBiasSample(RestProtocolBranch.C, favorsA: true);
		}
		else
		{
			LastTransportError = result.Error;
			RecordBiasSample(RestProtocolBranch.F, favorsA: false);
			ScheduleRetry();
		}

		_restCancellation?.Dispose();
		_restCancellation = null;
		_restTask = null;
		_restRequestPending = false;
		_pendingBatchCount = 0;
		ReevaluateDecision();
		PublishDecision();
	}

	private static async Task<RestPostResult> PostBatchAsync(
		string endpoint,
		string batchJson,
		CancellationToken cancellationToken)
	{
		using StringContent content = new(batchJson, Encoding.UTF8, "application/json");
		try
		{
			using HttpResponseMessage response = await RestHttpClient.PostAsync(
				endpoint,
				content,
				cancellationToken).ConfigureAwait(false);
			if (response.IsSuccessStatusCode)
				return new RestPostResult(true, string.Empty);

			return new RestPostResult(
				false,
				$"rest_response_failed:{(int)response.StatusCode}");
		}
		catch (HttpRequestException exception)
		{
			return new RestPostResult(
				false,
				$"rest_transport_failed:{exception.GetType().Name}");
		}
		catch (OperationCanceledException)
		{
			return new RestPostResult(false, "rest_request_timeout");
		}
	}

	private void ScheduleRetry()
	{
		_retryAttempt = Math.Min(_retryAttempt + 1, RestProtocolRules.MaximumRetryAttempts);
		_retryRemainingSeconds = RestProtocolRules.GetRetryDelaySeconds(_retryAttempt);
	}

	private void ReevaluateDecision()
	{
		CurrentDecision = RestProtocolRules.Evaluate(
			_restEndpointConfigured,
			_restRequestPending,
			IsP2PTransportAvailable,
			_outbox.Count > 0,
			isPayloadValid: true,
			isRestBackoffActive: _retryRemainingSeconds > 0.0f,
			new RestProtocolBiasSnapshot(
				_biasCounts[0],
				_biasCounts[1],
				_biasCounts[2],
				_biasCounts[3],
				_biasCounts[4],
				_biasCounts[5]));
	}

	private void PublishDecision()
	{
		Orchestrator? orchestrator = Orchestrator.Instance;
		if (orchestrator is null || !GodotObject.IsInstanceValid(orchestrator))
			return;

		string payload = JsonSerializer.Serialize(CurrentDecision);
		orchestrator.RaiseGameEvent(
			new StringName("network.rest_protocol_decision"),
			payload);
	}

	private readonly record struct RestPostResult(bool Succeeded, string Error);
}
