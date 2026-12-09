namespace Pug.Application.Data.Tests;

public class ApplicationDataTests
{
	[Fact]
	public void ScriptsAreNumberedFromZeroWithinEachVersionInDeclaredOrder()
	{
		UpgradeScript a = Script( "a" ), b = Script( "b" ), c = Script( "c" ), d = Script( "d" ), e = Script( "e" );

		TestApplicationData data = TestApplicationData.Declaring(
			new SchemaVersion( 1, new[] { a, b, c } ),
			new SchemaVersion( 2, new[] { d, e } ) );

		AssertScripts(
			data.GetSchemaUpgradeScripts( 0 ),
			( 1, 0, a ), ( 1, 1, b ), ( 1, 2, c ), ( 2, 0, d ), ( 2, 1, e ) );
	}

	[Fact]
	public void VersionsDeclaredOutOfOrderAreReturnedInAscendingVersionOrder()
	{
		UpgradeScript a = Script( "a" ), b = Script( "b" ), c = Script( "c" ), d = Script( "d" ), e = Script( "e" );

		TestApplicationData data = TestApplicationData.Declaring(
			new SchemaVersion( 3, new[] { e } ),
			new SchemaVersion( 1, new[] { a, b } ),
			new SchemaVersion( 2, new[] { c, d } ) );

		AssertScripts(
			data.GetSchemaUpgradeScripts( 0 ),
			( 1, 0, a ), ( 1, 1, b ), ( 2, 0, c ), ( 2, 1, d ), ( 3, 0, e ) );
	}

	[Fact]
	public void OnlyVersionsAboveTheCurrentVersionAreReturned()
	{
		UpgradeScript a = Script( "a" ), b = Script( "b" ), c = Script( "c" ), d = Script( "d" );

		TestApplicationData data = TestApplicationData.Declaring(
			new SchemaVersion( 1, new[] { a, b } ),
			new SchemaVersion( 2, new[] { c, d } ) );

		AssertScripts( data.GetSchemaUpgradeScripts( 1 ), ( 2, 0, c ), ( 2, 1, d ) );
		Assert.Empty( data.GetSchemaUpgradeScripts( 2 ) );
	}

	[Fact]
	public void ParameterlessOverloadReturnsTheScriptsOfEveryVersion()
	{
		UpgradeScript a = Script( "a" ), b = Script( "b" ), c = Script( "c" );

		TestApplicationData data = TestApplicationData.Declaring(
			new SchemaVersion( 5, new[] { c } ),
			new SchemaVersion( 4, new[] { a, b } ) );

		AssertScripts( data.GetSchemaUpgradeScripts(), ( 4, 0, a ), ( 4, 1, b ), ( 5, 0, c ) );
	}

	[Theory]
	[InlineData( false )]
	[InlineData( true )]
	public void NoDeclaredVersionsGiveEmptyLists( bool declareNull )
	{
		TestApplicationData data = declareNull ? TestApplicationData.DeclaringNull() : TestApplicationData.Declaring();

		Assert.Empty( data.GetSchemaUpgradeScripts() );
		Assert.Empty( data.GetSchemaUpgradeScripts( 0 ) );
	}

	[Fact]
	public void DuplicateVersionNumbersAreRejected()
	{
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>( () => TestApplicationData.Declaring(
			new SchemaVersion( 1, new[] { Script( "a" ) } ),
			new SchemaVersion( 2, new[] { Script( "b" ) } ),
			new SchemaVersion( 2, new[] { Script( "c" ) } ) ) );

		Assert.Contains( "schema version number(s) 2 more than once", exception.Message );
	}

	[Fact]
	public void LazilyProducedScriptsAreReadOncePerCall()
	{
		int enumerations = 0;

		IEnumerable<UpgradeScript> ProduceScripts()
		{
			enumerations++;

			yield return Script( "a" );
			yield return Script( "b" );
		}

		TestApplicationData data = TestApplicationData.Declaring( new SchemaVersion( 1, ProduceScripts() ) );

		List<SchemaUpgradeScript> scripts = data.GetSchemaUpgradeScripts( 0 ).ToList();

		Assert.Equal( 1, enumerations );
		Assert.Equal( new[] { "a", "b" }, scripts.Select( x => x.UpgradeScript.Name ) );
		Assert.Equal( new[] { 0, 1 }, scripts.Select( x => x.Sequence ) );
	}

	private static UpgradeScript Script( string name ) => new( name, string.Empty, $"-- {name}", $"-- undo {name}" );

	// Checks every (SchemaVersion, Sequence, UpgradeScript) triple and their order. The scripts are compared by
	// reference, so a script that moved to another position fails even if the labels line up.
	private static void AssertScripts(
		IEnumerable<SchemaUpgradeScript> actual,
		params (int SchemaVersion, int Sequence, UpgradeScript Script)[] expected )
	{
		List<SchemaUpgradeScript> actualList = actual.ToList();

		Assert.Equal( expected.Length, actualList.Count );

		for( int i = 0; i < expected.Length; i++ )
		{
			Assert.Equal( expected[i].SchemaVersion, actualList[i].SchemaVersion );
			Assert.Equal( expected[i].Sequence, actualList[i].Sequence );
			Assert.Same( expected[i].Script, actualList[i].UpgradeScript );
		}
	}

	// GetSchemaUpgradeScripts never opens a connection, so neither a connection string nor a DbProviderFactory is
	// needed, and IApplicationDataSession itself satisfies the session type's class constraint.
	private sealed class TestApplicationData : ApplicationData<IApplicationDataSession>
	{
		// The base constructor calls InitializeUpgradeScripts() before this class's constructor body runs, so the
		// versions cannot be passed in through a constructor parameter and an instance field. The factory methods
		// below park them in this thread-static field for the duration of the constructor call instead. The field
		// is thread-static because xUnit runs test classes in parallel.
		[ThreadStatic]
		private static SchemaVersion[]? _declaration;

		private TestApplicationData()
			: base( null!, null! )
		{
		}

		public static TestApplicationData Declaring( params SchemaVersion[] schemaVersions )
		{
			_declaration = schemaVersions;

			try
			{
				return new TestApplicationData();
			}
			finally
			{
				_declaration = null;
			}
		}

		// _declaration is null outside the Declaring factory method, so a constructor call made directly here
		// makes InitializeUpgradeScripts() return null.
		public static TestApplicationData DeclaringNull() => new();

		protected override IApplicationDataSession CreateApplicationDataSession(
			System.Data.IDbConnection databaseSession, System.Data.Common.DbProviderFactory dataAccessProvider )
			=> throw new NotSupportedException( "These tests do not open sessions." );

		protected override IEnumerable<SchemaVersion> InitializeUpgradeScripts() => _declaration!;
	}
}
