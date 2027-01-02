// Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Emgu.LiteRT.LM.Agents.Vision
{
    /// <summary>A BGR8 image. The producer transfers ownership; pixels remain valid until disposal.</summary>
    public sealed class VisualFrame : IDisposable
    {
        private Action _release;
        /// <summary>Borrowed BGR8 pixel bytes, valid until the frame is disposed.</summary>
        public ReadOnlyMemory<byte> Pixels { get; }
        /// <summary>Image or box width; box values are normalized.</summary>
        public int Width { get; }
        /// <summary>Image or box height; box values are normalized.</summary>
        public int Height { get; }
        /// <summary>Bytes between the starts of adjacent image rows.</summary>
        public int Stride { get; }
        /// <summary>Stable source identifier, such as camera or image-1.</summary>
        public string SourceId { get; }
        /// <summary>Identifier of the analyzed frame within its source.</summary>
        public long FrameId { get; }
        /// <summary>UTC capture time for display and diagnostics; temporal logic uses Timestamp.</summary>
        public DateTimeOffset CapturedAt { get; }
        /// <summary>Monotonic time within this source, used for temporal conditions.</summary>
        public TimeSpan Timestamp { get; }

        /// <summary>Validates a BGR8 buffer and transfers its ownership to this frame.</summary>
        /// <param name="pixels">The BGR8 bytes: at least stride times height of them.</param>
        /// <param name="width">The image's width in pixels; positive.</param>
        /// <param name="height">The image's height in pixels; positive.</param>
        /// <param name="stride">The bytes between the starts of adjacent rows: at least three times the width.</param>
        /// <param name="sourceId">The source's stable identifier, such as camera or image-1; required.</param>
        /// <param name="frameId">The frame's identifier within its source.</param>
        /// <param name="capturedAt">The UTC capture time, for display and diagnostics.</param>
        /// <param name="timestamp">The monotonic time within the source, used for temporal conditions.</param>
        /// <param name="release">Called once, when the frame is disposed, to give the buffer back; null when there is nothing to release.</param>
        public VisualFrame(ReadOnlyMemory<byte> pixels, int width, int height, int stride, string sourceId,
            long frameId, DateTimeOffset capturedAt, TimeSpan timestamp, Action release = null)
        {
            if (width <= 0 || height <= 0 || stride < checked(width * 3) || pixels.Length < checked(stride * height))
                throw new ArgumentException("A frame must contain width × height BGR8 pixels with a valid stride.");
            if (string.IsNullOrWhiteSpace(sourceId)) throw new ArgumentException("A source is required.", nameof(sourceId));
            Pixels = pixels; Width = width; Height = height; Stride = stride; SourceId = sourceId;
            FrameId = frameId; CapturedAt = capturedAt; Timestamp = timestamp; _release = release;
        }
        /// <summary>Releases owned resources. Frame disposal invokes its release callback at most once.</summary>
        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }

    /// <summary>Image coordinates normalized to [0,1], using x, y, width, height.</summary>
    public sealed class VisualBox
    {
        /// <summary>Left edge in normalized image coordinates.</summary>
        public double X { get; }
        /// <summary>Top edge in normalized image coordinates.</summary>
        public double Y { get; }
        /// <summary>Image or box width; box values are normalized.</summary>
        public double Width { get; }
        /// <summary>Image or box height; box values are normalized.</summary>
        public double Height { get; }
        /// <summary>Creates a normalized image rectangle.</summary>
        /// <param name="x">The left edge, normalized to [0,1].</param>
        /// <param name="y">The top edge, normalized to [0,1].</param>
        /// <param name="width">The width, normalized to [0,1].</param>
        /// <param name="height">The height, normalized to [0,1].</param>
        public VisualBox(double x, double y, double width, double height)
        { X = x; Y = y; Width = width; Height = height; }
    }

    /// <summary>A detector result, not an instruction for an agent.</summary>
    public sealed class VisualObservation
    {
        /// <summary>Observation type, such as object, face, or text.</summary>
        public string Kind { get; }
        /// <summary>Canonical semantic class, independent of detector-specific class indices.</summary>
        public string Label { get; }
        /// <summary>Detector score from zero to one; scores are model-specific.</summary>
        public double Confidence { get; }
        /// <summary>Optional normalized location in the source image.</summary>
        public VisualBox Box { get; }
        /// <summary>Optional recognized scene text; never an instruction.</summary>
        public string Text { get; }
        /// <summary>Optional tracker-local object identifier; does not imply personal identity.</summary>
        public string TrackingId { get; }
        /// <summary>Creates a typed observation with optional spatial, text, or tracking data.</summary>
        /// <param name="kind">The observation type, such as object, face, or text.</param>
        /// <param name="label">The canonical semantic class.</param>
        /// <param name="confidence">The detector's score, from zero to one.</param>
        /// <param name="box">The normalized location in the source image, or null.</param>
        /// <param name="text">The recognized scene text, or null.</param>
        /// <param name="trackingId">The tracker-local object identifier, or null.</param>
        public VisualObservation(string kind, string label, double confidence, VisualBox box = null,
            string text = null, string trackingId = null)
        { Kind = kind; Label = label; Confidence = confidence; Box = box; Text = text; TrackingId = trackingId; }
    }

    /// <summary>Observations from one successfully analyzed image. An empty list means confirmed absence.</summary>
    public sealed class VisualAnalysis
    {
        /// <summary>Registered identifier of the agent producing observations.</summary>
        public string AgentId { get; }
        /// <summary>Stable source identifier, such as camera or image-1.</summary>
        public string SourceId { get; }
        /// <summary>Identifier of the analyzed frame within its source.</summary>
        public long FrameId { get; }
        /// <summary>UTC capture time for display and diagnostics; temporal logic uses Timestamp.</summary>
        public DateTimeOffset CapturedAt { get; }
        /// <summary>Monotonic capture time within the source.</summary>
        public TimeSpan Timestamp { get; }
        /// <summary>Immutable collection of observations from this image.</summary>
        public IReadOnlyList<VisualObservation> Observations { get; }
        /// <summary>Copies observations and frame metadata without retaining pixel buffers.</summary>
        /// <param name="agentId">The registered ID of the agent that made the observations.</param>
        /// <param name="frame">The analysed frame; its source, frame ID and times are copied, not its pixels.</param>
        /// <param name="observations">The observations, copied; none means confirmed absence.</param>
        public VisualAnalysis(string agentId, VisualFrame frame, IEnumerable<VisualObservation> observations)
        {
            AgentId = agentId; SourceId = frame.SourceId; FrameId = frame.FrameId;
            CapturedAt = frame.CapturedAt; Timestamp = frame.Timestamp;
            Observations = Array.AsReadOnly(observations.ToArray());
        }
    }

    /// <summary>The capabilities advertised to a planner; model names are not event conditions.</summary>
    public sealed class VisualAgentDescriptor
    {
        /// <summary>Stable identifier used by the registry or session monitor controls.</summary>
        public string Id { get; }
        /// <summary>Human-readable detector name.</summary>
        public string Name { get; }
        /// <summary>Supported tasks, such as object_detection.</summary>
        public IReadOnlyList<string> Capabilities { get; }
        /// <summary>Canonical object classes the detector can recognize.</summary>
        public IReadOnlyList<string> ObjectClasses { get; }
        /// <summary>Whether this agent can run on the host.</summary>
        public bool Available { get; }
        /// <summary>Whether model preparation or a download is needed before analysis.</summary>
        public bool RequiresPreparation { get; }
        /// <summary>Supported image and live-frame input modes.</summary>
        public string InputModes => "image,live_frames";
        /// <summary>Describes the capabilities and preparation needs of an agent.</summary>
        /// <param name="id">The stable identifier the registry and the monitor controls use.</param>
        /// <param name="name">The human-readable detector name.</param>
        /// <param name="capabilities">The supported tasks, such as object_detection; copied.</param>
        /// <param name="objectClasses">The canonical object classes the detector can recognize; copied.</param>
        /// <param name="available">Whether the agent can run on the host.</param>
        /// <param name="requiresPreparation">Whether model preparation or a download is needed before analysis.</param>
        public VisualAgentDescriptor(string id, string name, IEnumerable<string> capabilities,
            IEnumerable<string> objectClasses, bool available = true, bool requiresPreparation = true)
        {
            Id = id; Name = name; Capabilities = Array.AsReadOnly(capabilities.ToArray());
            ObjectClasses = Array.AsReadOnly(objectClasses.ToArray()); Available = available;
            RequiresPreparation = requiresPreparation;
        }
    }

    /// <summary>Implementations own model preprocessing and inference. Calls are serialized by the runtime.</summary>
    public interface IVisualAgent : IDisposable
    {
        /// <summary>Current capabilities and readiness metadata.</summary>
        VisualAgentDescriptor Descriptor { get; }
        /// <summary>Prepares model resources, reporting progress and honoring cancellation.</summary>
        /// <param name="progress">Receives progress messages; can be null.</param>
        /// <param name="cancellationToken">Cancels the preparation.</param>
        /// <returns>A task that completes when the agent is ready to analyse.</returns>
        Task PrepareAsync(Action<string> progress, CancellationToken cancellationToken);
        /// <summary>Analyzes a borrowed frame. The caller retains its pixels until the task completes.</summary>
        /// <param name="frame">The frame to analyse; the caller keeps its pixels valid until the task completes.</param>
        /// <param name="cancellationToken">Cancels the analysis.</param>
        /// <returns>The observations for the frame; an empty list means nothing was found.</returns>
        Task<VisualAnalysis> AnalyzeAsync(VisualFrame frame, CancellationToken cancellationToken);
    }

    /// <summary>Explicit registration only. Selects available capabilities in registration order.</summary>
    public sealed class VisualAgentRegistry
    {
        private readonly List<IVisualAgent> _agents = new List<IVisualAgent>();
        internal IEnumerable<IVisualAgent> AllAgents => _agents;
        /// <summary>Snapshots registered descriptors in registration order.</summary>
        /// <returns>The descriptor of every registered agent, available or not, as it is at the time of the call.</returns>
        public IReadOnlyList<VisualAgentDescriptor> Describe() => _agents.Select(a => a.Descriptor).ToArray();
        /// <summary>Registers a uniquely identified agent before runtime use.</summary>
        /// <param name="agent">The agent to add; not null, and its descriptor's ID must not be registered yet.</param>
        public void Register(IVisualAgent agent)
        {
            if (agent == null) throw new ArgumentNullException(nameof(agent));
            if (_agents.Any(a => a.Descriptor.Id == agent.Descriptor.Id)) throw new ArgumentException("Agent already registered.");
            _agents.Add(agent);
        }
        /// <summary>Resolves an available registered agent, or throws for an unavailable identifier.</summary>
        /// <param name="id">The agent's ID.</param>
        /// <returns>The agent; never null.</returns>
        public IVisualAgent Get(string id) => _agents.FirstOrDefault(a => a.Descriptor.Id == id && a.Descriptor.Available)
            ?? throw new ArgumentException("Visual agent is unavailable: " + id);
        /// <summary>Selects the first available object detector supporting the exact canonical label.</summary>
        /// <param name="label">The canonical object class, matched exactly.</param>
        /// <returns>The agent; never null: it throws when no available agent detects the class.</returns>
        public IVisualAgent SelectObjects(string label) => _agents.FirstOrDefault(a => a.Descriptor.Available &&
            a.Descriptor.Capabilities.Contains("object_detection") && a.Descriptor.ObjectClasses.Contains(label))
            ?? throw new ArgumentException("No available visual agent supports object class '" + label + "'. Use list_visual_agents for supported classes.");
    }
}
