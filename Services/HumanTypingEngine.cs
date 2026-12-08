using System.Text;
using System.Windows.Threading;

namespace GhostCodeOverlay.Services;

public enum TypingFlowMode
{
    /// <summary>Types one line at a time, then waits until the user finishes typing it or presses Enter.</summary>
    LineByLineWait,
    /// <summary>Types continuously without stopping at the end of lines.</summary>
    Continuous
}

/// <summary>
/// Human-paced code typing engine with real-time typed-prefix erasing (so ghost text
/// never overlaps characters the user has already typed), calm speed control (0.2x–3.0x),
/// line-by-line wait, and auto-follow typing sync.
/// </summary>
public sealed class HumanTypingEngine
{
    private static readonly Dictionary<char, string> QwertyNeighbors = new()
    {
        ['a'] = "qwsz", ['b'] = "vghn", ['c'] = "xdfv", ['d'] = "serfcx",
        ['e'] = "wsdr", ['f'] = "drtgvc", ['g'] = "ftyhbv", ['h'] = "gyujnb",
        ['i'] = "ujko", ['j'] = "huikmn", ['k'] = "jiolm", ['l'] = "kop",
        ['m'] = "njk", ['n'] = "bhjm", ['o'] = "iklp", ['p'] = "ol",
        ['q'] = "wa", ['r'] = "edft", ['s'] = "awedxz", ['t'] = "rfgy",
        ['u'] = "yhji", ['v'] = "cfgb", ['w'] = "qase", ['x'] = "zsdc",
        ['y'] = "tghu", ['z'] = "asx"
    };

    private readonly DispatcherTimer _timer;
    private readonly Random _rng = new();
    private readonly StringBuilder _buffer = new();

    private string _source = string.Empty;
    private int _cursorIndex;
    private bool _pendingTypoFix;
    private bool _waitingForLoopRestart;
    private int _burstRemaining;

    private int _currentLineStartIndex;
    private int _currentLineRequiredChars;
    private int _userTypedCharsOnLine;
    private int _currentLineIndex;
    private DateTime _lastAutoAdvanceUtc = DateTime.MinValue;

    public event Action<string, string, double>? TextChanged; // (fullText, currentLineText, progress)
    public event Action<bool>? RunningStateChanged;
    public event Action<bool, int, int>? WaitingStateChanged; // (isWaiting, typedChars, targetChars)
    public event Action<int, int>? LineAdvanced; // (newLineIndex, linesStepped)
    public event Action? BlankEnterMovedDown; // User pressed Enter on an empty line before typing -> shift overlay down 1 line without skipping code!
    public event Action? CodeCompleted;

    public bool IsRunning { get; private set; }
    public bool IsWaitingForNextLine { get; private set; }
    public TypingFlowMode FlowMode { get; set; } = TypingFlowMode.LineByLineWait;
    public bool AutoAdvanceWhenLineTyped { get; set; }
    public bool LoopEnabled { get; set; }
    public bool RealisticTyposEnabled { get; set; } = true;
    public bool InstantLineReveal { get; set; }
    public double SpeedMultiplier { get; set; } = 0.85;

    public string SourceCode => _source;
    public string FullText => _buffer.ToString();
    public int CurrentLineIndex => _currentLineIndex;
    public int TotalLines => string.IsNullOrEmpty(_source) ? 0 : _source.Count(c => c == '\n') + 1;
    public double Progress => _source.Length == 0 ? 0.0 : (double)_cursorIndex / _source.Length;

    /// <summary>
    /// Number of non-indent characters the user has already typed on the active line
    /// (used to erase the typed prefix in real time so text never overlaps!).
    /// </summary>
    public int UserTypedCharsOnCurrentLine => _userTypedCharsOnLine;
    public int CurrentLineRequiredChars => _currentLineRequiredChars;

    public bool CurrentSourceLineHasLeadingIndent =>
        _currentLineStartIndex < _source.Length &&
        (_source[_currentLineStartIndex] == ' ' || _source[_currentLineStartIndex] == '\t');

    /// <summary>
    /// Returns a compact trimmed peek of the next upcoming non-empty line in the script
    /// so presenters always know what comes right after Enter.
    /// </summary>
    public string NextUpcomingLinePreview
    {
        get
        {
            if (string.IsNullOrEmpty(_source) || _currentLineStartIndex >= _source.Length)
                return string.Empty;

            int nl = _source.IndexOf('\n', _currentLineStartIndex);
            while (nl >= 0 && nl + 1 < _source.Length)
            {
                int nextStart = nl + 1;
                int nextEnd = _source.IndexOf('\n', nextStart);
                string candidate = (nextEnd < 0
                    ? _source[nextStart..]
                    : _source.Substring(nextStart, nextEnd - nextStart)).Trim();

                if (!string.IsNullOrEmpty(candidate))
                    return candidate.Length > 54 ? candidate[..51] + "..." : candidate;

                nl = nextEnd;
            }

            return string.Empty;
        }
    }

    public string CurrentLineText
    {
        get
        {
            string full = _buffer.ToString();
            int lastNl = full.LastIndexOf('\n');
            return lastNl < 0 ? full : full[(lastNl + 1)..];
        }
    }

    public HumanTypingEngine()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Render);
        _timer.Tick += OnTick;
    }

    public void LoadCode(string code, bool startImmediately = true)
    {
        // Normalize line endings, convert tabs to 4 spaces (so FormattedText width matches rendered
        // WPF Run width 1:1 on Go/C++/tabbed files!), strip trailing spaces, and trim outer blank lines.
        string normalized = (code ?? string.Empty)
            .Replace("\r\n", "\n")
            .Replace("\r", "\n")
            .Replace("\t", "    ");
        string[] lines = normalized.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = lines[i].TrimEnd(' ');
        }

        int firstNonEmpty = 0;
        while (firstNonEmpty < lines.Length && lines[firstNonEmpty].Length == 0)
            firstNonEmpty++;

        int lastNonEmpty = lines.Length - 1;
        while (lastNonEmpty >= firstNonEmpty && lines[lastNonEmpty].Length == 0)
            lastNonEmpty--;

        _source = firstNonEmpty <= lastNonEmpty
            ? string.Join("\n", lines[firstNonEmpty..(lastNonEmpty + 1)])
            : string.Empty;

        Restart(startImmediately);
    }

    public void Restart(bool startImmediately = true)
    {
        _timer.Stop();
        _buffer.Clear();
        _cursorIndex = 0;
        _currentLineStartIndex = 0;
        _currentLineRequiredChars = ComputeSourceLineTrimmedLength(0);
        _userTypedCharsOnLine = 0;
        _currentLineIndex = 0;
        _pendingTypoFix = false;
        _waitingForLoopRestart = false;
        _burstRemaining = 0;
        SetWaitingState(false);

        NotifyTextChanged();
        LineAdvanced?.Invoke(0, 0);

        if (startImmediately && _source.Length > 0)
        {
            if (InstantLineReveal && FlowMode == TypingFlowMode.LineByLineWait)
            {
                IsRunning = true;
                RunningStateChanged?.Invoke(true);
                RevealCurrentLineImmediately();
            }
            else
            {
                Resume();
            }
        }
        else
        {
            IsRunning = false;
            RunningStateChanged?.Invoke(false);
        }
    }

    private void ClearPendingTypoChar()
    {
        if (!_pendingTypoFix) return;
        _pendingTypoFix = false;
        if (_buffer.Length > 0)
            _buffer.Length -= 1;
    }

    private void RevealCurrentLineImmediately()
    {
        _timer.Stop();
        ClearPendingTypoChar();
        while (_cursorIndex < _source.Length && _source[_cursorIndex] != '\n')
        {
            _buffer.Append(_source[_cursorIndex++]);
        }
        NotifyTextChanged();
        EnterLineWaitState();
    }

    public void Resume()
    {
        if (_source.Length == 0) return;

        if (_cursorIndex >= _source.Length && !_waitingForLoopRestart)
        {
            Restart(true);
            return;
        }

        IsRunning = true;
        RunningStateChanged?.Invoke(true);

        if (!IsWaitingForNextLine)
        {
            ScheduleNext(140);
        }
    }

    public void Pause()
    {
        _timer.Stop();
        IsRunning = false;
        RunningStateChanged?.Invoke(false);
    }

    public void TogglePause()
    {
        if (IsRunning) Pause();
        else Resume();
    }

    public void SetFlowMode(TypingFlowMode mode)
    {
        FlowMode = mode;
        if (mode == TypingFlowMode.Continuous && IsWaitingForNextLine)
        {
            AdvanceToNextLine(fromAutoTrigger: false);
        }
    }

    public void NotifyUserEnter()
    {
        if (!IsRunning || FlowMode != TypingFlowMode.LineByLineWait) return;

        if ((DateTime.UtcNow - _lastAutoAdvanceUtc).TotalMilliseconds < 850)
            return;

        // If user pressed Enter BEFORE typing anything on this line (e.g. adding a blank spacer line),
        // move the ghost line down 1 line with their cursor instead of skipping the unwritten code line!
        if (_userTypedCharsOnLine == 0)
        {
            BlankEnterMovedDown?.Invoke();
            return;
        }

        if (IsWaitingForNextLine)
        {
            AdvanceToNextLine(fromAutoTrigger: false);
        }
        else
        {
            // User finished the line faster than animation and pressed Enter -> move cleanly to next line!
            SkipCurrentLineToNext();
        }
    }

    /// <summary>
    /// Tracks real characters typed by the user EVEN while the current line is still animating,
    /// so already-typed characters disappear immediately instead of overlapping!
    /// Ignores leading Space/Tab indentation before the first real character on a line.
    /// </summary>
    public void NotifyUserTypingKey(bool isWhitespaceKey)
    {
        if (!IsRunning || _source.Length == 0) return;

        // Ignore leading indentation spaces/tabs before the user starts typing actual code chars on this line
        if (_userTypedCharsOnLine == 0 && isWhitespaceKey)
            return;

        _userTypedCharsOnLine++;

        if (IsWaitingForNextLine)
        {
            WaitingStateChanged?.Invoke(true, _userTypedCharsOnLine, _currentLineRequiredChars);

            if (IsRunning
                && FlowMode == TypingFlowMode.LineByLineWait
                && AutoAdvanceWhenLineTyped
                && _currentLineRequiredChars >= 2
                && _userTypedCharsOnLine >= _currentLineRequiredChars)
            {
                AdvanceToNextLine(fromAutoTrigger: true);
                return;
            }
        }

        // Immediately re-render so the just-typed ghost character disappears cleanly!
        NotifyTextChanged();
    }

    public void NotifyUserBackspace()
    {
        if (!IsRunning || _userTypedCharsOnLine <= 0) return;
        _userTypedCharsOnLine--;

        if (IsWaitingForNextLine)
            WaitingStateChanged?.Invoke(true, _userTypedCharsOnLine, _currentLineRequiredChars);

        NotifyTextChanged();
    }

    /// <summary>
    /// Safely syncs typed character count from UIA's live editor text before the caret:
    /// - If the user cleared the line ("") -> resets typed count to 0 cleanly.
    /// - If the user typed text matching the start of our current ghost line (including VS Code
    ///   Tab autocomplete!) -> syncs to the exact matching prefix length!
    /// - If the user clicked onto an UNRELATED existing line in the editor -> ignores it so we
    ///   NEVER accidentally erase the ghost line!
    /// </summary>
    public void SyncFromActualEditorTextBeforeCaret(string typedBeforeCaret)
    {
        if (!IsRunning || _source.Length == 0) return;

        string typedTrimmed = typedBeforeCaret.TrimStart(' ', '\t');
        if (typedTrimmed.Length == 0)
        {
            if (_userTypedCharsOnLine != 0)
            {
                _userTypedCharsOnLine = 0;
                if (IsWaitingForNextLine)
                    WaitingStateChanged?.Invoke(true, 0, _currentLineRequiredChars);
                NotifyTextChanged();
            }
            return;
        }

        string expectedLine = GetCurrentSourceLineTrimmed();
        if (expectedLine.Length == 0) return;

        // Compute longest matching prefix (case-sensitive, allowing 1-char typo tolerance only after prefix match)
        int matchLen = ComputeMatchingPrefixLength(typedTrimmed, expectedLine);

        // Reject completely unrelated text (e.g. clicking an existing comment line in VS Code!)
        if (matchLen == 0)
            return;

        // Only advance/shrink when the typed text substantially matches our ghost line prefix
        if (typedTrimmed.Length > matchLen + 2)
            return;

        int synced = Math.Min(expectedLine.Length, matchLen);
        if (synced == _userTypedCharsOnLine) return;

        _userTypedCharsOnLine = synced;
        if (IsWaitingForNextLine)
            WaitingStateChanged?.Invoke(true, _userTypedCharsOnLine, _currentLineRequiredChars);

        NotifyTextChanged();
    }

    public static int ComputeMatchingPrefixLength(string typedTrimmed, string expectedTrimmed)
    {
        int max = Math.Min(typedTrimmed.Length, expectedTrimmed.Length);
        int i = 0;
        while (i < max && typedTrimmed[i] == expectedTrimmed[i]) i++;
        return i;
    }

    private string GetCurrentSourceLineTrimmed()
    {
        if (_currentLineStartIndex >= _source.Length) return string.Empty;
        int nl = _source.IndexOf('\n', _currentLineStartIndex);
        int end = nl < 0 ? _source.Length : nl;
        return _source.Substring(_currentLineStartIndex, end - _currentLineStartIndex).Trim();
    }

    public void AdvanceNextLineManual()
    {
        if (_source.Length == 0) return;

        if (IsWaitingForNextLine)
        {
            if (!IsRunning)
            {
                IsRunning = true;
                RunningStateChanged?.Invoke(true);
            }
            AdvanceToNextLine(fromAutoTrigger: false);
            return;
        }

        if (_cursorIndex >= _source.Length)
        {
            Restart(true);
            return;
        }

        if (FlowMode == TypingFlowMode.LineByLineWait)
        {
            RevealCurrentLineImmediately();
        }
    }

    /// <summary>
    /// Steps cleanly back to the previous non-empty code line (e.g. if the user accidentally
    /// double-pressed Enter or skipped a line), immediately showing it ready to type!
    /// </summary>
    public bool StepPreviousLineManual()
    {
        if (_source.Length == 0) return false;

        _timer.Stop();
        ClearPendingTypoChar();

        // Find start offset of previous non-empty line before _currentLineStartIndex
        int searchPos = _currentLineStartIndex - 1;
        if (searchPos < 0)
        {
            // Already on Line 1: simply reset typed count on Line 1 cleanly
            _userTypedCharsOnLine = 0;
            if (!IsRunning)
            {
                IsRunning = true;
                RunningStateChanged?.Invoke(true);
            }
            if (_cursorIndex == 0 && InstantLineReveal && FlowMode == TypingFlowMode.LineByLineWait)
                RevealCurrentLineImmediately();
            else
            {
                NotifyTextChanged();
                if (IsWaitingForNextLine)
                    WaitingStateChanged?.Invoke(true, 0, _currentLineRequiredChars);
            }
            return false;
        }

        // Skip backwards over newline(s) and any blank spacer lines
        int targetLineEnd = searchPos;
        int targetLineStart = 0;
        while (targetLineEnd >= 0)
        {
            while (targetLineEnd >= 0 && _source[targetLineEnd] == '\n')
                targetLineEnd--;

            if (targetLineEnd < 0)
            {
                targetLineStart = 0;
                break;
            }

            int prevNl = _source.LastIndexOf('\n', targetLineEnd);
            targetLineStart = prevNl < 0 ? 0 : prevNl + 1;
            string candidate = _source.Substring(targetLineStart, targetLineEnd - targetLineStart + 1);
            if (!string.IsNullOrWhiteSpace(candidate))
                break;

            targetLineEnd = prevNl - 1;
        }

        // Rebuild buffer up to targetLineStart cleanly and compute exact line index
        int lineIdx = 0;
        for (int i = 0; i < targetLineStart; i++)
        {
            if (_source[i] == '\n') lineIdx++;
        }

        _buffer.Clear();
        if (targetLineStart > 0)
            _buffer.Append(_source, 0, targetLineStart);

        _cursorIndex = targetLineStart;
        _currentLineStartIndex = targetLineStart;
        _currentLineIndex = lineIdx;
        _currentLineRequiredChars = ComputeSourceLineTrimmedLength(_currentLineStartIndex);
        _userTypedCharsOnLine = 0;
        _waitingForLoopRestart = false;
        _burstRemaining = 0;

        IsRunning = true;
        RunningStateChanged?.Invoke(true);

        // Reveal the stepped-back line immediately so the presenter sees it right away with zero delay!
        while (_cursorIndex < _source.Length && _source[_cursorIndex] != '\n')
        {
            _buffer.Append(_source[_cursorIndex++]);
        }

        SetWaitingState(FlowMode == TypingFlowMode.LineByLineWait);
        NotifyTextChanged();
        LineAdvanced?.Invoke(_currentLineIndex, -1);

        if (FlowMode == TypingFlowMode.Continuous)
            ScheduleNext(180);

        return true;
    }

    private void SkipCurrentLineToNext()
    {
        _timer.Stop();
        ClearPendingTypoChar();
        while (_cursorIndex < _source.Length && _source[_cursorIndex] != '\n')
        {
            _buffer.Append(_source[_cursorIndex++]);
        }
        AdvanceToNextLine(fromAutoTrigger: false);
    }

    private void CompleteOrLoop()
    {
        if (LoopEnabled)
        {
            Restart(true);
            return;
        }

        // Clear completed ghost line completely so nothing stays overlaid on top of finished code!
        _buffer.Clear();
        _userTypedCharsOnLine = 0;
        IsRunning = false;
        NotifyTextChanged();
        RunningStateChanged?.Invoke(false);
        CodeCompleted?.Invoke();
    }

    private void AdvanceToNextLine(bool fromAutoTrigger)
    {
        if (fromAutoTrigger)
            _lastAutoAdvanceUtc = DateTime.UtcNow;

        if (_cursorIndex >= _source.Length)
        {
            SetWaitingState(false);
            CompleteOrLoop();
            return;
        }

        while (_cursorIndex < _source.Length && _source[_cursorIndex] == '\n')
        {
            _buffer.Append('\n');
            _cursorIndex++;
            _currentLineIndex++;

            // Skip blank spacer lines in source; always step visual overlay by 1 line (matching user's single Enter!)
            int peek = _cursorIndex;
            while (peek < _source.Length && (_source[peek] == ' ' || _source[peek] == '\t')) peek++;
            if (peek < _source.Length && _source[peek] == '\n')
            {
                _cursorIndex = peek;
                continue;
            }
            break;
        }

        if (_cursorIndex >= _source.Length)
        {
            SetWaitingState(false);
            CompleteOrLoop();
            return;
        }

        _currentLineStartIndex = _cursorIndex;
        _currentLineRequiredChars = ComputeSourceLineTrimmedLength(_currentLineStartIndex);
        _userTypedCharsOnLine = 0;

        // Fire waiting=false AFTER _currentLineIndex updates so the dock status badge immediately shows the NEW line number!
        SetWaitingState(false);
        NotifyTextChanged();
        LineAdvanced?.Invoke(_currentLineIndex, 1);

        if (InstantLineReveal && FlowMode == TypingFlowMode.LineByLineWait)
        {
            RevealCurrentLineImmediately();
            return;
        }

        ScheduleNext(fromAutoTrigger ? 180 : 65);
    }

    private void EnterLineWaitState()
    {
        _timer.Stop();

        string lineContent = _source.Substring(
            _currentLineStartIndex,
            Math.Max(0, _cursorIndex - _currentLineStartIndex)).Trim();

        _currentLineRequiredChars = Math.Max(1, lineContent.Length);

        // If user already typed the entire line while it was still animating, auto-advance cleanly!
        if (IsRunning
            && FlowMode == TypingFlowMode.LineByLineWait
            && AutoAdvanceWhenLineTyped
            && _currentLineRequiredChars >= 2
            && _userTypedCharsOnLine >= _currentLineRequiredChars)
        {
            AdvanceToNextLine(fromAutoTrigger: true);
            return;
        }

        SetWaitingState(true);
    }

    private int ComputeSourceLineTrimmedLength(int lineStart)
    {
        if (lineStart >= _source.Length) return 0;
        int nl = _source.IndexOf('\n', lineStart);
        int end = nl < 0 ? _source.Length : nl;
        return Math.Max(1, _source.Substring(lineStart, end - lineStart).Trim().Length);
    }

    private void SetWaitingState(bool waiting)
    {
        IsWaitingForNextLine = waiting;
        WaitingStateChanged?.Invoke(waiting, _userTypedCharsOnLine, _currentLineRequiredChars);
    }

    private void NotifyTextChanged()
    {
        TextChanged?.Invoke(_buffer.ToString(), CurrentLineText, Progress);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _timer.Stop();
        if (!IsRunning || IsWaitingForNextLine) return;

        if (_waitingForLoopRestart)
        {
            _waitingForLoopRestart = false;
            Restart(true);
            return;
        }

        if (_pendingTypoFix)
        {
            _pendingTypoFix = false;
            if (_buffer.Length > 0) _buffer.Length -= 1;
            NotifyTextChanged();
            ScheduleNext(_rng.Next(130, 230));
            return;
        }

        if (_cursorIndex >= _source.Length)
        {
            if (FlowMode == TypingFlowMode.LineByLineWait)
            {
                EnterLineWaitState();
            }
            else if (LoopEnabled)
            {
                _waitingForLoopRestart = true;
                ScheduleNext(2600);
            }
            else
            {
                IsRunning = false;
                RunningStateChanged?.Invoke(false);
                CodeCompleted?.Invoke();
            }
            return;
        }

        char next = _source[_cursorIndex];

        if (next == '\n' && FlowMode == TypingFlowMode.LineByLineWait)
        {
            string lineSoFar = _source.Substring(
                _currentLineStartIndex,
                Math.Max(0, _cursorIndex - _currentLineStartIndex));

            if (string.IsNullOrWhiteSpace(lineSoFar))
            {
                _buffer.Append('\n');
                _cursorIndex++;
                _currentLineIndex++;
                _currentLineStartIndex = _cursorIndex;
                _currentLineRequiredChars = ComputeSourceLineTrimmedLength(_currentLineStartIndex);
                _userTypedCharsOnLine = 0;
                NotifyTextChanged();
                LineAdvanced?.Invoke(_currentLineIndex, 1);
                ScheduleNext(140);
                return;
            }

            EnterLineWaitState();
            return;
        }

        if ((next == ' ' || next == '\t') && (_buffer.Length == 0 || _buffer[^1] == '\n'))
        {
            while (_cursorIndex < _source.Length && (_source[_cursorIndex] == ' ' || _source[_cursorIndex] == '\t'))
            {
                _buffer.Append(_source[_cursorIndex++]);
            }
            NotifyTextChanged();
            ScheduleNext(_rng.Next(70, 140));
            return;
        }

        if (RealisticTyposEnabled
            && char.IsLower(next)
            && QwertyNeighbors.TryGetValue(next, out string? neighbors)
            && _rng.NextDouble() < 0.020)
        {
            char wrongChar = neighbors[_rng.Next(neighbors.Length)];
            _buffer.Append(wrongChar);
            _pendingTypoFix = true;
            NotifyTextChanged();
            ScheduleNext(_rng.Next(210, 380));
            return;
        }

        _buffer.Append(next);
        _cursorIndex++;
        if (next == '\n')
        {
            _currentLineIndex++;
            _currentLineStartIndex = _cursorIndex;
            _currentLineRequiredChars = ComputeSourceLineTrimmedLength(_currentLineStartIndex);
            _userTypedCharsOnLine = 0;
            LineAdvanced?.Invoke(_currentLineIndex, 1);
        }
        NotifyTextChanged();

        ScheduleNext(ComputeNextDelayMs(next));
    }

    private int ComputeNextDelayMs(char typedChar)
    {
        if (typedChar == '\n')
        {
            _burstRemaining = 0;
            bool nextIsBlank = _cursorIndex < _source.Length && _source[_cursorIndex] == '\n';
            return nextIsBlank ? _rng.Next(480, 820) : _rng.Next(280, 520);
        }

        if (typedChar is '{' or '}' or '(' or ')' or ';' or ':' or '=' or '>' or '<')
        {
            _burstRemaining = 0;
            return _rng.Next(145, 255);
        }

        if (typedChar == ' ')
        {
            if (_rng.NextDouble() < 0.30)
                _burstRemaining = _rng.Next(3, 6);
            return _rng.Next(110, 195);
        }

        if (_burstRemaining > 0)
        {
            _burstRemaining--;
            return _rng.Next(75, 125);
        }

        if (_rng.NextDouble() < 0.04)
            return _rng.Next(260, 440);

        return _rng.Next(105, 175);
    }

    private void ScheduleNext(int baseMs)
    {
        double speed = Math.Clamp(SpeedMultiplier, 0.15, 3.0);
        int scaled = Math.Max(18, (int)Math.Round(baseMs / speed));
        _timer.Interval = TimeSpan.FromMilliseconds(scaled);
        _timer.Start();
    }
}
