// Derived from TinyCsvParser, MIT; copyright Philipp Wagner and Contributors.
// ReadLogicalRecordSync, IsComment and SplitLine semantics use the pinned upstream.
// This owned UTF-16 buffer API does not provide Stream, Encoding or entity mapping.
using System;
using Sharpest.CompilerServices;
using TinyCsvParser.Models;

namespace TinyCsvParser.Native;

public enum CsvRecordKind { Data, Comment, Error }

public struct CsvBufferReader
{
    private char[] _input;
    private CsvFieldRange[] _ranges;
    private CsvOptions _options;
    private int _position;
    private int _lineNumber;
    private int _nextRecordIndex;
    private bool _initialized;
    private bool _hasCurrent;
    private CsvRecordKind _kind;
    private int _start;
    private int _length;
    private int _count;
    private int _recordIndex;
    private int _recordLine;
    private int _linesConsumed;

    public static CsvBufferReader Create(char[] input, CsvOptions options, int capacity)
    {
        return new CsvBufferReader
        {
            _input=input, _ranges=new CsvFieldRange[capacity], _options=options,
            _lineNumber=1, _recordIndex=-1
        };
    }

    // Keep the reusable range allocation and options; replace the owned input.
    public void Reset(char[] input)
    {
        _input=input;
        _position=0;
        _lineNumber=1;
        _nextRecordIndex=0;
        _initialized=false;
        ClearCurrent();
    }

    private void ClearCurrent()
    {
        _hasCurrent=false;
        _kind=CsvRecordKind.Data;
        _start=0;
        _length=0;
        _count=0;
        _recordIndex=-1;
        _recordLine=0;
        _linesConsumed=0;
    }

    [ReadOnlyReceiver] public bool HasCurrent()=>_hasCurrent;
    [ReadOnlyReceiver] public CsvRecordKind CurrentKind()=>_kind;
    [ReadOnlyReceiver] public int CurrentRecordIndex()=>_recordIndex;
    [ReadOnlyReceiver] public int CurrentLineNumber()=>_recordLine;
    [ReadOnlyReceiver] public int CurrentLinesConsumed()=>_linesConsumed;
    [ReadOnlyReceiver] public int RangeCapacity()=>_ranges.Length;

    [ReadOnlyReceiver]
    public ReadOnlySpan<char> CurrentText()
    {
        ReadOnlySpan<char> input=_input;
        return input.Slice(_start,_length);
    }

    [ReadOnlyReceiver]
    public ReadOnlySpan<CsvFieldRange> CurrentRanges()
    {
        ReadOnlySpan<CsvFieldRange> ranges=_ranges;
        return ranges.Slice(0,_count);
    }

    public bool MoveNext(out CsvMappingError? error)
    {
        error=null;
        ClearCurrent();
        while (_position<_input.Length)
        {
            bool malformed;
            ReadRecord(out malformed);
            _recordLine=_lineNumber;
            _lineNumber+=_linesConsumed;
            if (malformed)
            {
                _kind=CsvRecordKind.Error;
                _recordIndex=_nextRecordIndex++;
                error=new CsvMappingError(_recordIndex,_recordLine,0,"Unclosed quote at end of file");
                _hasCurrent=true;
                return true;
            }
            if (IsComment(_start,_length))
            {
                _kind=CsvRecordKind.Comment;
                _recordIndex=-1;
                _hasCurrent=true;
                return true;
            }
            if (!_initialized)
            {
                _initialized=true;
                if (_options.SkipHeader) continue;
            }

            bool overflow;
            _recordIndex=_nextRecordIndex++;
            ReadOnlySpan<char> input=_input;
            var line=input.Slice(_start,_length);
            _count=CsvTokenizer.SplitLine(line,_ranges,in _options,_recordIndex,_recordLine,out overflow,out error);
            while (overflow)
            {
                int capacity=_ranges.Length;
                // Match the native array size contract; avoid integer overflow.
                if (capacity>int.MaxValue/2) capacity=int.MaxValue;
                else capacity=capacity==0?1:capacity*2;
                _ranges=new CsvFieldRange[capacity];
                _count=CsvTokenizer.SplitLine(line,_ranges,in _options,_recordIndex,_recordLine,out overflow,out error);
            }
            _kind=error is null?CsvRecordKind.Data:CsvRecordKind.Error;
            _hasCurrent=true;
            return true;
        }
        ClearCurrent();
        return false;
    }

    // Read physical lines without copying; retain exact intervening terminators.
    private void ReadRecord(out bool malformed)
    {
        _start=_position;
        _count=0;
        _linesConsumed=0;
        bool inQuotes=false;
        malformed=false;
        while (_position<_input.Length)
        {
            int lineStart=_position;
            int end=lineStart;
            while (end<_input.Length&&_input[end]!='\r'&&_input[end]!='\n') end++;
            int next=end;
            if (next<_input.Length)
            {
                char terminator=_input[next++];
                if (terminator=='\r'&&next<_input.Length&&_input[next]=='\n') next++;
            }
            _linesConsumed++;
            _position=next;
            if (_linesConsumed==1&&IsComment(lineStart,end-lineStart))
            {
                _length=end-_start;
                return;
            }

            bool fieldStart=_linesConsumed==1;
            for (int i=lineStart;i<end;i++)
            {
                if (inQuotes&&_input[i]==_options.EscapeChar&&i+1<end&&
                    (_input[i+1]==_options.QuoteChar||_input[i+1]==_options.EscapeChar)) i++;
                else if (_input[i]==_options.QuoteChar&&(inQuotes||fieldStart)) inQuotes=!inQuotes;
                fieldStart=!inQuotes&&_input[i]==_options.Delimiter;
            }
            if (!inQuotes)
            {
                _length=end-_start;
                return;
            }
        }
        // The upstream StringBuilder also includes a final quoted line break.
        _length=_position-_start;
        malformed=inQuotes;
    }

    [ReadOnlyReceiver]
    private bool IsComment(int start,int length)
    {
        if (!_options.CommentCharacter.HasValue) return false;
        int end=start+length;
        while (start<end&&IsWhiteSpace(_input[start])) start++;
        return start<end&&_input[start]==_options.CommentCharacter.Value;
    }

    private static bool IsWhiteSpace(char value)
    {
        return value>='\t'&&value<='\r'||value==' '||value==(char)0x85||value==(char)0xa0||
            value==(char)0x1680||value>=(char)0x2000&&value<=(char)0x200a||
            value==(char)0x2028||value==(char)0x2029||value==(char)0x202f||
            value==(char)0x205f||value==(char)0x3000;
    }
}
