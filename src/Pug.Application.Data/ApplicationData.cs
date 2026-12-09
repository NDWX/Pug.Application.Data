using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;

namespace Pug.Application.Data
{
	public abstract class ApplicationData<T>
		: IApplicationData<T>
		where T : class, IApplicationDataSession
	{
		private readonly string _location;
		private readonly DbProviderFactory _dataProvider;
		private readonly SchemaVersion[] _schemaVersions;

		/// <exception cref="InvalidOperationException">
		/// <see cref="InitializeUpgradeScripts"/> declares the same schema version number more than once.
		/// </exception>
		protected ApplicationData(string location, DbProviderFactory dataProvider)
		{
			this._location = location;
			this._dataProvider = dataProvider;

			// The versions are read once and sorted here, so that GetSchemaUpgradeScripts returns them in ascending
			// Number order whatever order InitializeUpgradeScripts() declared them in. A null result means that no
			// schema versions are declared.
			SchemaVersion[] schemaVersions =
				( InitializeUpgradeScripts() ?? Enumerable.Empty<SchemaVersion>() ).OrderBy( x => x.Number ).ToArray();

			// Two versions with the same Number would give their scripts colliding (SchemaVersion, Sequence) labels,
			// and a database recorded as being at that version could not say which of the two it had applied.
			int[] duplicateNumbers =
				( from schemaVersion in schemaVersions group schemaVersion by schemaVersion.Number into versionGroup where versionGroup.Count() > 1 select versionGroup.Key ).ToArray();

			if( duplicateNumbers.Length > 0 )
				throw new InvalidOperationException(
					$"{GetType().FullName}.InitializeUpgradeScripts() declares schema version number(s) {string.Join( ", ", duplicateNumbers )} more than once. Each schema version number must be unique." );

			_schemaVersions = schemaVersions;
		}

		protected string Location
		{
			get
			{
				return _location;
			}
		}

		protected DbProviderFactory DataAccessProvider
		{
			get
			{
				return _dataProvider;
			}
		}

		public T GetSession()
		{
			IDbConnection connection = _dataProvider.CreateConnection();
			connection.ConnectionString = _location;

			try
			{
				connection.Open();
			}
			catch ( Exception exception )
			{
				throw new UnableToConnect( "Unable to connect to database given the connection string and DbProviderFactory", exception );
			}

			return CreateApplicationDataSession( connection, DataAccessProvider);
		}

		protected abstract T CreateApplicationDataSession(IDbConnection databaseSession, DbProviderFactory dataAccessProvider );

		/// <summary>
		/// Declares the schema versions and their upgrade scripts. It is called once, by the constructor, before
		/// the derived class's constructor body runs.
		/// </summary>
		/// <returns>
		/// The schema versions, in any order; each version number must be unique. The scripts of each version must
		/// be listed in the order they are to run. <see langword="null"/> or an empty sequence means that no schema
		/// versions are declared.
		/// </returns>
		protected abstract IEnumerable<SchemaVersion> InitializeUpgradeScripts();

		/// <summary>
		/// Lists the upgrade scripts of every schema version whose number is greater than
		/// <paramref name="currentVersion"/>, in the order they are to run.
		/// </summary>
		/// <returns>
		/// The scripts in ascending schema version order, and within a version in declared order.
		/// <see cref="SchemaUpgradeScript.Sequence"/> is each script's zero-based position within its version.
		/// The list is empty when no version is pending.
		/// </returns>
		public IEnumerable<SchemaUpgradeScript> GetSchemaUpgradeScripts(int currentVersion)
		{
			return ListUpgradeScripts( from schemaVersion in _schemaVersions where schemaVersion.Number > currentVersion select schemaVersion );
		}

		/// <summary>
		/// Lists the upgrade scripts of every declared schema version, in the order they are to run, as
		/// <see cref="GetSchemaUpgradeScripts(int)"/> does. The list is empty when no versions are declared.
		/// </summary>
		public IEnumerable<SchemaUpgradeScript> GetSchemaUpgradeScripts()
		{
			// Every declared version is pending. Passing them all on directly, instead of computing
			// "lowest version number - 1" as the current version, needs no special case when none are declared.
			return ListUpgradeScripts( _schemaVersions );
		}

		// pendingVersions must already be in ascending Number order; the constructor sorts _schemaVersions.
		private static List<SchemaUpgradeScript> ListUpgradeScripts( IEnumerable<SchemaVersion> pendingVersions )
		{
			List<SchemaUpgradeScript> upgradeScripts = new();

			foreach( SchemaVersion schemaVersion in pendingVersions )
			{
				// The index overload of Select gives each script its zero-based position within its version.
				upgradeScripts.AddRange(
					schemaVersion.UpgradeScripts.Select( ( upgradeScript, index ) => new SchemaUpgradeScript( schemaVersion.Number, index, upgradeScript ) ) );
			}

			return upgradeScripts;
		}
	}
}
