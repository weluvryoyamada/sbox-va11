using Va11HallA.Formats;

namespace Va11HallA;

/// <summary>
/// Mounts VA-11 Hall-A: Cyberpunk Bartender Action from the player's own Steam install.
/// </summary>
public sealed class GameMount : BaseGameMount
{
	const long AppId = 447530;

	public override string Ident => "va11halla";
	public override string Title => "VA-11 Hall-A";
	public override long? SteamAppId => AppId;

	// A sprite this tall, and taller than it is wide, is assumed to be a person and gets a spawnable prefab.
	// Tune these once you've seen what the game actually contains.
	const int CharacterMinHeight = 128;
	const int MaxCachedPages = 6;

	BaseFileSystem _files;
	readonly Dictionary<string, string> _fileIndex = new( StringComparer.OrdinalIgnoreCase );
	readonly Dictionary<(string, int), (byte[] Pixels, int Width, int Height)> _pages = new();

	protected override void Initialize( InitializeContext context )
	{
		if ( !context.IsAppInstalled( AppId ) )
			return;

		_files = context.GetFileSystem( AppId );
		IsInstalled = _files is not null;
	}

	protected override void Shutdown()
	{
		_pages.Clear();
		_fileIndex.Clear();
	}

	protected override Task Mount( MountContext context )
	{
		Shutdown();

		foreach ( var path in _files.FindFile( "/", "*", true ) )
			_fileIndex.TryAdd( System.IO.Path.GetFileName( path ), path );

		var dataPath = new[] { "data.win", "game.unx", "game.ios" }
			.Select( n => _fileIndex.GetValueOrDefault( n ) )
			.FirstOrDefault( p => p is not null );

		if ( dataPath is null )
		{
			Log.Warning( "No GameMaker data file found in the VA-11 Hall-A install" );
			return Task.CompletedTask;
		}

		var data = Index( dataPath );
		var used = new HashSet<string>( StringComparer.OrdinalIgnoreCase );

		foreach ( var sprite in data.Sprites )
		{
			var name = Unique( used, "sprites/" + Clean( sprite.Name ) );
			var frames = new List<string>();

			for ( int i = 0; i < sprite.Frames.Count; i++ )
			{
				var frame = $"{name}/{i:000}";
				context.Add( ResourceType.Texture, frame, new FrameTexture( dataPath, data, sprite.Frames[i] ) );
				frames.Add( $"mount://{Ident}/{frame}.vtex" );

				// Models are what Sandbox lists as props. The first frame goes in one tidy folder, the rest in another.
				var prop = i == 0 ? $"props/{name["sprites/".Length..]}" : $"prop_frames/{name["sprites/".Length..]}/{i:000}";
				context.Add( ResourceType.Model, prop, new CutoutModel( dataPath, data, sprite.Frames[i] ) );
			}

			bool character = sprite.Height >= CharacterMinHeight && sprite.Height > sprite.Width;
			context.Add( ResourceType.GameResource, $"{name}.sprite", new SpriteResource( frames ) );

			if ( character )
			{
				var prefab = new CharacterPrefab( sprite.Name, $"mount://{Ident}/{name}.sprite", sprite.Width, sprite.Height );
				prefab.Tags.Add( "entity" );
				context.Add( ResourceType.PrefabFile, $"characters/{Clean( sprite.Name )}", prefab );
			}
		}

		foreach ( var background in data.Backgrounds )
		{
			var name = Unique( used, "backgrounds/" + Clean( background.Name ) );
			context.Add( ResourceType.Texture, name, new FrameTexture( dataPath, data, background.Item ) );
			context.Add( ResourceType.Model, $"prop_{name}", new CutoutModel( dataPath, data, background.Item ) );
		}

		AddSounds( context, data, dataPath, used );

		var missing = data.Pages.Count( p => p is null );
		if ( missing > 0 ) Log.Warning( $"{missing} texture pages use a format this mount can't decode" );
		Log.Info( $"VA-11 Hall-A: {data.Sprites.Count} sprites, {data.Backgrounds.Count} backgrounds, {data.Sounds.Count} sounds (bytecode {data.BytecodeVersion})" );

		// A full name list for browsing, written next to s&box's other data files. Failing to write it is harmless.
		try
		{
			var lines = new List<string> { "# sprites (name, frames, width x height)" };
			lines.AddRange( data.Sprites.Select( x => $"{x.Name}\t{x.Frames.Count}\t{x.Width}x{x.Height}" ) );
			lines.Add( "# backgrounds" );
			lines.AddRange( data.Backgrounds.Select( x => x.Name ) );
			lines.Add( "# sounds" );
			lines.AddRange( data.Sounds.Select( x => x.Name ) );
			FileSystem.Data.WriteAllText( "va11halla_names.txt", string.Join( "\n", lines ) );
			Log.Info( "VA-11 Hall-A: wrote the name list to va11halla_names.txt in the s&box data folder" );
		}
		catch ( Exception e )
		{
			Log.Warning( $"Couldn't write the name list: {e.Message}" );
		}

		IsMounted = true;
		return Task.CompletedTask;
	}

	void AddSounds( MountContext context, GameMakerData data, string dataPath, HashSet<string> used )
	{
		var groups = new Dictionary<int, (string Path, GameMakerData Data)> { [0] = (dataPath, data) };
		var referenced = new HashSet<string>( StringComparer.OrdinalIgnoreCase );

		foreach ( var sound in data.Sounds )
		{
			string path = null;
			Blob? blob = null;

			if ( sound.IsInAudioChunk )
			{
				if ( !groups.TryGetValue( sound.Group, out var group ) )
				{
					var file = _fileIndex.GetValueOrDefault( $"audiogroup{sound.Group}.dat" );
					groups[sound.Group] = group = (file, file is null ? null : Index( file ));
				}

				if ( group.Data is not null && sound.AudioId < group.Data.Audio.Count )
				{
					path = group.Path;
					blob = group.Data.Audio[sound.AudioId];
				}
			}
			else
			{
				// Streamed from a loose file next to the data file
				var file = System.IO.Path.GetFileName( sound.File.Replace( '\\', '/' ) );
				path = _fileIndex.GetValueOrDefault( file ) ?? _fileIndex.GetValueOrDefault( sound.Name + ".ogg" );
				if ( path is not null ) referenced.Add( path );
			}

			if ( path is not null )
				context.Add( ResourceType.Sound, Unique( used, "sounds/" + Clean( sound.Name ) ), new GameSound( path, blob ) );
		}

		foreach ( var path in _fileIndex.Values.Where( p => p.EndsWith( ".ogg", StringComparison.OrdinalIgnoreCase ) && !referenced.Contains( p ) ) )
			context.Add( ResourceType.Sound, Unique( used, "music/" + Clean( System.IO.Path.GetFileNameWithoutExtension( path ) ) ), new GameSound( path, null ) );
	}

	GameMakerData Index( string path )
	{
		using var stream = _files.OpenRead( path );
		return new GameMakerData( stream );
	}

	internal byte[] Read( string path, Blob? blob )
	{
		using var stream = _files.OpenRead( path );
		var (offset, length) = blob is { } b ? (b.Offset, b.Length) : (0L, checked((int)stream.Length));
		stream.Position = offset;
		var bytes = new byte[length];
		for ( int read = 0; read < length; )
		{
			int n = stream.Read( bytes, read, length - read );
			if ( n <= 0 ) throw new EndOfStreamException( path );
			read += n;
		}
		return bytes;
	}

	// Decoded atlas pages are large and shared by many frames, so keep a few around.
	internal (byte[] Pixels, int Width, int Height) Page( string path, int index, Blob blob )
	{
		lock ( _pages )
		{
			if ( _pages.TryGetValue( (path, index), out var page ) ) return page;

			using var bitmap = Bitmap.CreateFromBytes( Read( path, blob ) );
			var colors = bitmap.GetPixels32();
			var pixels = new byte[colors.Length * 4];
			for ( int i = 0; i < colors.Length; i++ )
			{
				pixels[i * 4] = colors[i].r;
				pixels[i * 4 + 1] = colors[i].g;
				pixels[i * 4 + 2] = colors[i].b;
				pixels[i * 4 + 3] = colors[i].a;
			}

			if ( _pages.Count >= MaxCachedPages ) _pages.Clear();
			return _pages[(path, index)] = (pixels, bitmap.Width, bitmap.Height);
		}
	}

	static string Clean( string name )
	{
		var chars = name.Select( c => char.IsLetterOrDigit( c ) || c is '_' or '-' ? c : '_' ).ToArray();
		return chars.Length == 0 ? "unnamed" : new string( chars );
	}

	static string Unique( HashSet<string> used, string path )
	{
		var result = path;
		for ( int i = 2; !used.Add( result ); i++ ) result = $"{path}_{i}";
		return result;
	}
}
