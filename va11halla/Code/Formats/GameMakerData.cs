using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Va11HallA.Formats;

// Reader for GameMaker's FORM container (data.win / game.unx / game.ios / audiogroupN.dat).
// Only indexes while constructing; pixel and audio payloads are read on demand.
// No engine types here, so it can be tested outside s&box.

public readonly record struct PageItem( int SourceX, int SourceY, int SourceWidth, int SourceHeight,
	int TargetX, int TargetY, int TargetWidth, int TargetHeight, int Width, int Height, int Page );

public sealed record SpriteEntry( string Name, int Width, int Height, IReadOnlyList<PageItem> Frames );

public sealed record BackgroundEntry( string Name, PageItem Item );

public sealed record SoundEntry( string Name, int Flags, string Type, string File, int Group, int AudioId )
{
	// 0x1 = embedded, 0x2 = compressed (stored in an AUDO chunk)
	public bool IsInAudioChunk => (Flags & 0x3) != 0 && AudioId >= 0;
}

public readonly record struct Blob( long Offset, int Length );

public sealed class GameMakerData
{
	readonly Stream _stream;
	readonly BinaryReader _reader;
	readonly Dictionary<string, (long Start, long Length)> _chunks = new();

	public List<SpriteEntry> Sprites { get; } = new();
	public List<BackgroundEntry> Backgrounds { get; } = new();
	public List<SoundEntry> Sounds { get; } = new();
	/// <summary>PNG texture pages by index. Null where the page is in a format we don't decode.</summary>
	public List<Blob?> Pages { get; } = new();
	public List<Blob> Audio { get; } = new();
	public int BytecodeVersion { get; private set; }

	public GameMakerData( Stream stream )
	{
		_stream = stream;
		_reader = new BinaryReader( stream );

		if ( stream.Length < 8 || Tag( 0 ) != "FORM" )
			throw new InvalidDataException( "Not a GameMaker data file (no FORM header)" );

		long end = Math.Min( stream.Length, 8L + U32( 4 ) );
		for ( long at = 8; at + 8 <= end; )
		{
			var name = Tag( at );
			long length = U32( at + 4 );
			if ( length > end - at - 8 ) throw new InvalidDataException( $"Chunk {name} runs past the end of the file" );
			_chunks[name] = (at + 8, length);
			at += 8 + length;
		}

		if ( _chunks.TryGetValue( "GEN8", out var gen ) && gen.Length >= 2 )
		{
			_stream.Position = gen.Start + 1;
			BytecodeVersion = _reader.ReadByte();
		}

		ReadPages();
		ReadSprites();
		ReadBackgrounds();
		ReadSounds();
		ReadAudio();

		// Nothing below this point reads through the indexing stream.
		_stream = null;
		_reader = null;
	}

	uint U32( long at )
	{
		if ( at < 0 || at + 4 > _stream.Length ) throw new InvalidDataException( $"Offset {at} is outside the file" );
		_stream.Position = at;
		return _reader.ReadUInt32();
	}

	string Tag( long at )
	{
		if ( at < 0 || at + 4 > _stream.Length ) throw new InvalidDataException( $"Offset {at} is outside the file" );
		_stream.Position = at;
		return Encoding.ASCII.GetString( _reader.ReadBytes( 4 ) );
	}

	// String pointers point at the characters; the length sits 4 bytes before.
	string String( long pointer )
	{
		if ( pointer < 4 || pointer >= _stream.Length ) return "";
		uint length = U32( pointer - 4 );
		if ( length > 4096 || pointer + length > _stream.Length ) return "";
		_stream.Position = pointer;
		return Encoding.UTF8.GetString( _reader.ReadBytes( (int)length ) );
	}

	// Most chunks are: count, then that many absolute pointers.
	uint[] Pointers( long at )
	{
		uint count = U32( at );
		if ( count > (_stream.Length - at - 4) / 4 ) throw new InvalidDataException( $"Bad pointer list at {at}" );
		var list = new uint[count];
		for ( int i = 0; i < list.Length; i++ ) list[i] = _reader.ReadUInt32();
		return list;
	}

	uint[] Chunk( string name ) => _chunks.TryGetValue( name, out var c ) && c.Length >= 4 ? Pointers( c.Start ) : Array.Empty<uint>();

	PageItem? Item( long at )
	{
		if ( at == 0 || at + 22 > _stream.Length ) return null;
		_stream.Position = at;
		Span<int> v = stackalloc int[11];
		for ( int i = 0; i < v.Length; i++ ) v[i] = _reader.ReadUInt16();
		return new PageItem( v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9], v[10] );
	}

	void ReadPages()
	{
		foreach ( var entry in Chunk( "TXTR" ) )
		{
			Blob? page = null;
			// The data pointer's position moved between GameMaker versions, so look for the PNG signature.
			for ( int field = 1; field < 8 && page is null; field++ )
			{
				long at = entry + field * 4L;
				if ( at + 4 > _stream.Length ) break;
				page = Png( U32( at ) );
			}
			Pages.Add( page );
		}
	}

	Blob? Png( long start )
	{
		if ( start == 0 || start + 8 > _stream.Length || U32( start ) != 0x474E5089 ) return null;

		for ( long at = start + 8; at + 12 <= _stream.Length; )
		{
			_stream.Position = at;
			var head = _reader.ReadBytes( 8 );
			long length = ((long)head[0] << 24) | ((long)head[1] << 16) | ((long)head[2] << 8) | head[3];
			at += 12 + length;
			if ( head[4] == 'I' && head[5] == 'E' && head[6] == 'N' && head[7] == 'D' && at <= _stream.Length )
				return new Blob( start, checked((int)(at - start)) );
		}
		return null;
	}

	void ReadSprites()
	{
		foreach ( var entry in Chunk( "SPRT" ) )
		{
			if ( entry == 0 ) continue;
			var name = String( U32( entry ) );
			int width = (int)U32( entry + 4 );
			int height = (int)U32( entry + 8 );

			// name, size, 4 margins, 3 flags, bbox mode, mask mode, origin = 14 fields
			long at = entry + 56;
			if ( U32( at ) == 0xFFFFFFFF )
			{
				// GameMaker Studio 2 header: -1, version, type, speed, speed type, [sequence], [nine slice]
				uint version = U32( at + 4 );
				if ( U32( at + 8 ) != 0 ) continue; // vector and Spine sprites
				at += 20 + (version >= 2 ? 4 : 0) + (version >= 3 ? 4 : 0);
			}

			var frames = new List<PageItem>();
			foreach ( var pointer in Pointers( at ) )
				if ( Item( pointer ) is { } item ) frames.Add( item );

			if ( frames.Count > 0 ) Sprites.Add( new SpriteEntry( name, width, height, frames ) );
		}
	}

	void ReadBackgrounds()
	{
		foreach ( var entry in Chunk( "BGND" ) )
		{
			if ( entry == 0 ) continue;
			// name, transparent, smooth, preload, page item
			var name = String( U32( entry ) );
			if ( Item( U32( entry + 16 ) ) is { } item ) Backgrounds.Add( new BackgroundEntry( name, item ) );
		}
	}

	void ReadSounds()
	{
		foreach ( var entry in Chunk( "SOND" ) )
		{
			if ( entry == 0 ) continue;
			var name = String( U32( entry ) );
			int flags = (int)U32( entry + 4 );
			var type = String( U32( entry + 8 ) );
			var file = String( U32( entry + 12 ) );
			// effects, volume, pitch, then group and audio id
			int group = BytecodeVersion >= 14 ? (int)U32( entry + 28 ) : 0;
			int audioId = (int)U32( entry + 32 );
			Sounds.Add( new SoundEntry( name, flags, type, file, group, audioId ) );
		}
	}

	void ReadAudio()
	{
		foreach ( var entry in Chunk( "AUDO" ) )
		{
			uint length = U32( entry );
			// Keep the slot even when broken, audio ids are indices into this list.
			bool valid = length <= int.MaxValue && entry + 4L + length <= _stream.Length;
			Audio.Add( valid ? new Blob( entry + 4, (int)length ) : default );
		}
	}

	/// <summary>
	/// Crop RGBA pixels to the box around everything opaque enough to be drawn. Null if nothing is.
	/// </summary>
	public static byte[] Trim( byte[] pixels, int width, int height, out int trimmedWidth, out int trimmedHeight )
	{
		int left = width, top = height, right = -1, bottom = -1;
		for ( int y = 0; y < height; y++ )
			for ( int x = 0; x < width; x++ )
			{
				if ( pixels[(y * width + x) * 4 + 3] < 128 ) continue;
				left = Math.Min( left, x );
				right = Math.Max( right, x );
				top = Math.Min( top, y );
				bottom = Math.Max( bottom, y );
			}

		trimmedWidth = right - left + 1;
		trimmedHeight = bottom - top + 1;
		if ( right < 0 )
		{
			trimmedWidth = trimmedHeight = 0;
			return null;
		}

		var output = new byte[trimmedWidth * trimmedHeight * 4];
		for ( int y = 0; y < trimmedHeight; y++ )
			Array.Copy( pixels, ((top + y) * width + left) * 4, output, y * trimmedWidth * 4, trimmedWidth * 4 );
		return output;
	}

	/// <summary>
	/// Cut a frame out of a decoded RGBA page and place it on its untrimmed canvas.
	/// </summary>
	public static byte[] Compose( ReadOnlySpan<byte> page, int pageWidth, int pageHeight, PageItem item, out int width, out int height )
	{
		width = Math.Max( 1, item.Width );
		height = Math.Max( 1, item.Height );
		if ( (long)width * height > 4096 * 4096 ) throw new InvalidDataException( "Frame is unreasonably large" );
		var output = new byte[width * height * 4];

		for ( int y = 0; y < item.TargetHeight; y++ )
		{
			int dy = item.TargetY + y;
			int sy = item.SourceY + y * item.SourceHeight / item.TargetHeight;
			if ( dy >= height || sy >= pageHeight ) break;

			for ( int x = 0; x < item.TargetWidth; x++ )
			{
				int dx = item.TargetX + x;
				int sx = item.SourceX + x * item.SourceWidth / item.TargetWidth;
				if ( dx >= width || sx >= pageWidth ) break;
				page.Slice( (sy * pageWidth + sx) * 4, 4 ).CopyTo( output.AsSpan( (dy * width + dx) * 4, 4 ) );
			}
		}
		return output;
	}
}
