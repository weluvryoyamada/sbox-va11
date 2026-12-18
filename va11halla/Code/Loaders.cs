using Va11HallA.Formats;

namespace Va11HallA;

internal sealed class FrameTexture( string dataPath, GameMakerData data, PageItem item ) : ResourceLoader<GameMount>
{
	protected override object Load()
	{
		if ( item.Page >= data.Pages.Count || data.Pages[item.Page] is not { } blob ) return null;

		var page = Host.Page( dataPath, item.Page, blob );
		var pixels = GameMakerData.Compose( page.Pixels, page.Width, page.Height, item, out var width, out var height );
		return Texture.Create( width, height ).WithName( Path ).WithData( pixels ).Finish();
	}
}

// A flat, double-sided cardboard cutout of one frame, with a box to collide with.
internal sealed class CutoutModel( string dataPath, GameMakerData data, PageItem item ) : ResourceLoader<GameMount>
{
	// One scale for everything, so a glass stays small next to a person. Change to taste.
	const float UnitsPerPixel = 0.25f;
	const float MaxSize = 256f;
	const float HalfThickness = 1f;

	protected override object Load()
	{
		if ( item.Page >= data.Pages.Count || data.Pages[item.Page] is not { } blob ) return null;

		var page = Host.Page( dataPath, item.Page, blob );
		var canvas = GameMakerData.Compose( page.Pixels, page.Width, page.Height, item, out var canvasWidth, out var canvasHeight );
		var pixels = GameMakerData.Trim( canvas, canvasWidth, canvasHeight, out var width, out var height );
		if ( pixels is null ) return null;

		// The engine's own shader, so nothing has to be compiled. Pixels with half or less alpha are cut out.
		var material = Material.Create( $"{Path}.vmat", "shaders/complex.shader" );
		material.SetFeature( "F_ALPHA_TEST", 1 );
		material.SetFeature( "F_RENDER_BACKFACES", 1 );
		material.Set( "g_tColor", Texture.Create( width, height ).WithData( pixels ).Finish() );

		var scale = MathF.Min( UnitsPerPixel, MaxSize / Math.Max( width, height ) );
		float half = width * scale / 2, tall = height * scale;

		// Faces +X and stands on its origin. The material draws both sides.
		var normal = new Vector3( 1, 0, 0 );
		var tangent = new Vector3( 0, 1, 0 );
		var vertices = new List<Vertex>
		{
			new( new Vector3( 0, -half, tall ), normal, tangent, new Vector4( 0, 0, 0, 0 ) ),
			new( new Vector3( 0, half, tall ), normal, tangent, new Vector4( 1, 0, 0, 0 ) ),
			new( new Vector3( 0, half, 0 ), normal, tangent, new Vector4( 1, 1, 0, 0 ) ),
			new( new Vector3( 0, -half, 0 ), normal, tangent, new Vector4( 0, 1, 0, 0 ) ),
		};

		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( 6, new List<int> { 0, 1, 2, 0, 2, 3 } );
		mesh.Bounds = new BBox( new Vector3( -HalfThickness, -half, 0 ), new Vector3( HalfThickness, half, tall ) );

		return Model.Builder
			.WithName( Path )
			.AddMesh( mesh )
			.AddCollisionBox( new Vector3( HalfThickness, half, tall / 2 ), new Vector3( 0, 0, tall / 2 ) )
			.WithMass( 10 )
			.Create();
	}
}

internal sealed class SpriteResource( List<string> frames ) : ResourceLoader<GameMount>
{
	protected override object Load()
	{
		var textures = frames.Select( f => Texture.Load( f, false ) ).Where( t => t is { IsError: false } ).ToList();
		if ( textures.Count == 0 ) return null;

		var sprite = Sprite.FromTextures( textures, 8f );
		// Anchor at the feet
		sprite.Animations[0].Origin = new Vector2( 0.5f, 1f );
		return sprite;
	}
}

internal sealed class CharacterPrefab( string title, string spritePath, int width, int height ) : ResourceLoader<GameMount>
{
	// Roughly the height of an s&box player
	const float WorldHeight = 72f;

	protected override object Load()
	{
		if ( GameResource.Load<Sprite>( spritePath ) is not { } sprite ) return null;

		var builder = new PrefabBuilder().WithName( Path ).WithMetadata( "Title", title ).WithMetadata( "Group", Host.Title );
		using ( builder.Scope() )
		{
			Game.ActiveScene.Enabled = false;
			var go = new GameObject( true, title ) { NetworkMode = NetworkMode.Object };

			var renderer = go.AddComponent<SpriteRenderer>();
			renderer.Sprite = sprite;
			renderer.Size = new Vector2( WorldHeight * width / height, WorldHeight );
			renderer.TextureFilter = Sandbox.Rendering.FilterMode.Point;
			// Frames are mostly expressions rather than a loop, so start still
			renderer.PlaybackSpeed = 0;

			// Something to hit with the physgun
			var box = go.AddComponent<BoxCollider>();
			box.Scale = new Vector3( 8, WorldHeight * width / height * 0.6f, WorldHeight );
			box.Center = new Vector3( 0, 0, WorldHeight / 2 );
			go.AddComponent<Rigidbody>().Locking = new() { Pitch = true, Roll = true };
		}
		return builder.Create();
	}
}

internal sealed class GameSound( string path, Blob? blob ) : ResourceLoader<GameMount>
{
	protected override object Load()
	{
		var data = Host.Read( path, blob );
		if ( data.Length < 4 ) return null;

		bool music = RelativePath.StartsWith( "music/" ) || Name.StartsWith( "mus", StringComparison.OrdinalIgnoreCase ) || blob is null;
		var options = new SoundFile.LoadOptions { Loop = music };

		if ( data.AsSpan( 0, 4 ).SequenceEqual( "OggS"u8 ) ) return SoundFile.FromOgg( Path, data, options );
		if ( data.AsSpan( 0, 4 ).SequenceEqual( "RIFF"u8 ) ) return SoundFile.FromWav( Path, data, options );
		return SoundFile.FromMp3( Path, data, options );
	}
}
