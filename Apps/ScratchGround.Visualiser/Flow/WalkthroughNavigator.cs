using ScratchGround.Visualiser.Analysis;

namespace ScratchGround.Visualiser.Flow;

internal static class WalkthroughNavigator
{
    private sealed record OrderedCall(CallSite Call, int GlobalIndex, int Offset);

    internal static WalkthroughState Start(CodeIndex index, SymbolId root, FlowLink? registration = null)
    {
        ArgumentNullException.ThrowIfNull(index);
        if (index.FindNode(root) is not { Kind: AnalysisNodeKind.Method })
        {
            throw new ArgumentException("A walkthrough must start at an indexed source method.", nameof(root));
        }

        if (registration is not null &&
            (registration.Kind != FlowLinkKind.Registration || registration.Target != root))
        {
            throw new ArgumentException("The callback link must register the walkthrough root.", nameof(registration));
        }

        return new(root, Array.AsReadOnly(new[] { new WalkthroughFrame(root, 0) }), [], [], registration, [],
            registration is null
                ? "Hypothetical source path; no code was executed."
                : $"Separate callback scenario via {registration.CallbackName}; not a continuation of startup.");
    }

    internal static IReadOnlyList<WalkthroughCallOption> GetAvailableCalls(CodeIndex index, WalkthroughState state,
        int limit = 8)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(state);
        if (limit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(limit));
        }

        WalkthroughFrame frame = state.Frames[^1];
        OrderedCall[] calls = index.Calls.Select((call, globalIndex) => (Call: call, GlobalIndex: globalIndex))
            .Where(item => item.Call.Caller == frame.Method)
            .OrderBy(item => item.Call.Location?.FilePath, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Call.Location?.Line ?? 0)
            .ThenBy(item => item.Call.Location?.Column ?? 0)
            .ThenBy(item => item.GlobalIndex)
            .Select((item, offset) => new OrderedCall(item.Call, item.GlobalIndex, offset))
            .ToArray();
        int first = frame.NextCallOffset;
        while (first < calls.Length && !BranchIsCompatible(calls[first].Call, state.Assumptions))
        {
            first++;
        }

        if (first >= calls.Length)
        {
            return Array.Empty<WalkthroughCallOption>();
        }

        OrderedCall selected = calls[first];
        int groupEnd = first + 1;
        while (groupEnd < calls.Length && SameCallSite(selected.Call, calls[groupEnd].Call))
        {
            groupEnd++;
        }

        return Array.AsReadOnly(calls.Skip(first).Take(groupEnd - first).Where(item =>
                BranchIsCompatible(item.Call, state.Assumptions))
            .Take(limit)
            .Select(item => new WalkthroughCallOption(item.GlobalIndex.ToString(), groupEnd, item.Call))
            .ToArray());
    }

    internal static IReadOnlyList<BranchSite> GetAvailableBranches(CodeIndex index, WalkthroughState state)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(state);
        return index.Branches.Where(branch => branch.Method == state.CurrentMethod).ToArray();
    }

    internal static WalkthroughState AssumeBranch(CodeIndex index, WalkthroughState state, string branchId,
        string alternative)
    {
        BranchSite? branch = index.Branches.FirstOrDefault(candidate =>
            candidate.Id == branchId && candidate.Method == state.CurrentMethod);
        if (branch is null || !branch.Alternatives.Contains(alternative, StringComparer.Ordinal))
        {
            return state with { Status = "That branch choice is not available in the current method." };
        }

        WalkthroughSnapshot[] history = PushHistory(state);
        WalkthroughAssumption[] assumptions = state.Assumptions
            .Where(assumption => assumption.BranchId != branchId)
            .Append(new(branch.Id, branch.Predicate, alternative))
            .ToArray();
        return state with
        {
            Assumptions = Array.AsReadOnly(assumptions),
            History = Array.AsReadOnly(history),
            Status =
            $"Assumed `{branch.Predicate}` selects `{alternative}`. This is a user choice, not a condition evaluation."
        };
    }

    internal static WalkthroughState StepOver(CodeIndex index, WalkthroughState state, string callId) =>
        Step(index, state, callId, enterTarget: false);

    internal static WalkthroughState StepInto(CodeIndex index, WalkthroughState state, string callId) =>
        Step(index, state, callId, enterTarget: true);

    internal static WalkthroughState StepOut(WalkthroughState state)
    {
        if (state.Frames.Count <= 1)
        {
            return state with { Status = "Already at the scenario root." };
        }

        WalkthroughSnapshot[] history = PushHistory(state);
        WalkthroughFrame[] frames = state.Frames.Take(state.Frames.Count - 1).ToArray();
        SymbolId method = frames[^1].Method;
        WalkthroughStep[] steps = state.Steps.Append(new("Step out", method, null,
            "Returned to the caller in the hypothetical stack.")).ToArray();
        return state with
        {
            Frames = Array.AsReadOnly(frames),
            Steps = Array.AsReadOnly(steps),
            History = Array.AsReadOnly(history),
            Status = "Stepped out of the selected hypothetical frame."
        };
    }

    internal static WalkthroughState Back(WalkthroughState state)
    {
        if (state.History.Count == 0)
        {
            return state with { Status = "There is no earlier walkthrough state." };
        }

        WalkthroughSnapshot snapshot = state.History[^1];
        return state with
        {
            Frames = snapshot.Frames,
            Steps = snapshot.Steps,
            Assumptions = snapshot.Assumptions,
            History = Array.AsReadOnly(state.History.Take(state.History.Count - 1).ToArray()),
            Status = snapshot.Status
        };
    }

    internal static WalkthroughState Reset(CodeIndex index, WalkthroughState state) =>
        Start(index, state.ScenarioRoot, state.Registration);

    private static WalkthroughState Step(CodeIndex index, WalkthroughState state, string callId, bool enterTarget)
    {
        if (state.Steps.Count >= WalkthroughState.MaximumSteps)
        {
            return state with { Status = $"Stopped at the {WalkthroughState.MaximumSteps}-step walkthrough limit." };
        }

        WalkthroughCallOption? option = GetAvailableCalls(index, state, int.MaxValue)
            .FirstOrDefault(candidate => candidate.Id == callId);
        if (option is null)
        {
            return state with { Status = "That call is not a next step in the current hypothetical path." };
        }

        AnalysisNode? target = index.FindNode(option.Call.Target);
        if (enterTarget && target?.Kind != AnalysisNodeKind.Method)
        {
            return state with
            {
                Status = "This target is external or unresolved; step over it or inspect the boundary."
            };
        }

        if (enterTarget && state.Frames.Count >= WalkthroughState.MaximumDepth)
        {
            return state with { Status = $"Stopped at the {WalkthroughState.MaximumDepth}-frame walkthrough limit." };
        }

        WalkthroughSnapshot[] history = PushHistory(state);
        WalkthroughFrame[] frames = state.Frames.ToArray();
        frames[^1] = frames[^1] with { NextCallOffset = option.NextCallOffset };
        if (enterTarget)
        {
            frames = frames.Append(new(option.Call.Target, 0)).ToArray();
        }

        WalkthroughAssumption[] assumptions = state.Assumptions.ToArray();
        string assumptionText = string.Empty;
        if (option.Call.BranchId is { } branchId && option.Call.BranchPredicate is { } predicate &&
            option.Call.BranchArm is { } arm && !assumptions.Any(assumption => assumption.BranchId == branchId))
        {
            assumptions = assumptions.Append(new(branchId, predicate, arm)).ToArray();
            assumptionText = $"Assumed `{predicate}` selects `{arm}`. ";
        }

        bool candidate = option.Call.Resolution == CallResolution.CandidateTarget;
        string summary = assumptionText + (candidate
            ? "Selected one candidate target; runtime dispatch is not resolved."
            : option.Call.Expression);
        WalkthroughStep[] steps = state.Steps.Append(new(enterTarget ? "Step into" : "Step over",
            option.Call.Caller, option.Call, summary)).ToArray();
        return state with
        {
            Frames = Array.AsReadOnly(frames),
            Steps = Array.AsReadOnly(steps),
            Assumptions = Array.AsReadOnly(assumptions),
            History = Array.AsReadOnly(history),
            Status =
            $"{assumptionText}{(enterTarget ? "Entered" : "Stepped over")} a possible source call; this is hypothetical."
        };
    }

    private static WalkthroughSnapshot[] PushHistory(WalkthroughState state) => state.History
        .Append(new(Array.AsReadOnly(state.Frames.ToArray()), Array.AsReadOnly(state.Steps.ToArray()),
            Array.AsReadOnly(state.Assumptions.ToArray()), state.Status))
        .ToArray();

    private static bool BranchIsCompatible(CallSite call, IReadOnlyList<WalkthroughAssumption> assumptions)
    {
        if (call.BranchId is null)
        {
            return true;
        }

        WalkthroughAssumption? assumption = assumptions.FirstOrDefault(candidate =>
            candidate.BranchId == call.BranchId);
        return assumption is null || assumption.Alternative == call.BranchArm;
    }

    private static bool SameCallSite(CallSite left, CallSite right) =>
        left.Caller == right.Caller && left.Location == right.Location && left.Expression == right.Expression &&
        left.BranchId == right.BranchId && left.BranchArm == right.BranchArm;
}