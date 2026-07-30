using Microsoft.EntityFrameworkCore;
namespace Dashboard.Infrastructure.Data;
public static class DatabaseSchemaInitializer
{
 public static void EnsureFutureUserTables(NovaDbContext db)
 {
  db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS DashboardPreferences (Id INTEGER NOT NULL CONSTRAINT PK_DashboardPreferences PRIMARY KEY AUTOINCREMENT, UserId INTEGER NOT NULL, Key TEXT NOT NULL, Value TEXT NOT NULL, UpdatedAt TEXT NOT NULL, CONSTRAINT FK_DashboardPreferences_Users_UserId FOREIGN KEY (UserId) REFERENCES Users (Id) ON DELETE CASCADE);");
  db.Database.ExecuteSqlRaw("CREATE UNIQUE INDEX IF NOT EXISTS IX_DashboardPreferences_UserId_Key ON DashboardPreferences (UserId, Key);");
  db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS ThemePreferences (Id INTEGER NOT NULL CONSTRAINT PK_ThemePreferences PRIMARY KEY AUTOINCREMENT, UserId INTEGER NOT NULL, ThemeName TEXT NOT NULL, ThemeJson TEXT NULL, UpdatedAt TEXT NOT NULL, CONSTRAINT FK_ThemePreferences_Users_UserId FOREIGN KEY (UserId) REFERENCES Users (Id) ON DELETE CASCADE);");
  db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS WidgetConfigurations (Id INTEGER NOT NULL CONSTRAINT PK_WidgetConfigurations PRIMARY KEY AUTOINCREMENT, UserId INTEGER NOT NULL, WidgetId TEXT NOT NULL, ConfigurationJson TEXT NOT NULL, UpdatedAt TEXT NOT NULL, CONSTRAINT FK_WidgetConfigurations_Users_UserId FOREIGN KEY (UserId) REFERENCES Users (Id) ON DELETE CASCADE);");
  db.Database.ExecuteSqlRaw("CREATE UNIQUE INDEX IF NOT EXISTS IX_WidgetConfigurations_UserId_WidgetId ON WidgetConfigurations (UserId, WidgetId);");
  db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS DashboardPages (Id INTEGER NOT NULL CONSTRAINT PK_DashboardPages PRIMARY KEY AUTOINCREMENT, UserId INTEGER NOT NULL, PageId TEXT NOT NULL, Name TEXT NOT NULL, SortOrder INTEGER NOT NULL, LayoutJson TEXT NOT NULL, UpdatedAt TEXT NOT NULL, CONSTRAINT FK_DashboardPages_Users_UserId FOREIGN KEY (UserId) REFERENCES Users (Id) ON DELETE CASCADE);");
  db.Database.ExecuteSqlRaw("CREATE UNIQUE INDEX IF NOT EXISTS IX_DashboardPages_UserId_PageId ON DashboardPages (UserId, PageId);");
  db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS UserSettings (Id INTEGER NOT NULL CONSTRAINT PK_UserSettings PRIMARY KEY AUTOINCREMENT, UserId INTEGER NOT NULL, Key TEXT NOT NULL, Value TEXT NOT NULL, UpdatedAt TEXT NOT NULL, CONSTRAINT FK_UserSettings_Users_UserId FOREIGN KEY (UserId) REFERENCES Users (Id) ON DELETE CASCADE);");
  db.Database.ExecuteSqlRaw("CREATE UNIQUE INDEX IF NOT EXISTS IX_UserSettings_UserId_Key ON UserSettings (UserId, Key);");
  db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS UserApiKeys (Id INTEGER NOT NULL CONSTRAINT PK_UserApiKeys PRIMARY KEY AUTOINCREMENT, UserId INTEGER NOT NULL, Provider TEXT NOT NULL, EncryptedValue TEXT NOT NULL, CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL, CONSTRAINT FK_UserApiKeys_Users_UserId FOREIGN KEY (UserId) REFERENCES Users (Id) ON DELETE CASCADE);");
  db.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS Favorites (Id INTEGER NOT NULL CONSTRAINT PK_Favorites PRIMARY KEY AUTOINCREMENT, UserId INTEGER NOT NULL, Kind TEXT NOT NULL, Value TEXT NOT NULL, CreatedAt TEXT NOT NULL, CONSTRAINT FK_Favorites_Users_UserId FOREIGN KEY (UserId) REFERENCES Users (Id) ON DELETE CASCADE);");
 }
}
