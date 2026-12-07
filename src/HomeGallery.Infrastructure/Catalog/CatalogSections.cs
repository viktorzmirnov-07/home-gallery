using HomeGallery.Application;

namespace HomeGallery.Infrastructure.Catalog;

public sealed partial class SqliteGalleryCatalog
{
    private void InitializeSections()
    {
        using var tx = database.BeginTransaction();
        using var command = Command("""
            CREATE TABLE IF NOT EXISTS gallery_sections(
                id TEXT PRIMARY KEY, name TEXT NOT NULL COLLATE NOCASE UNIQUE, visible INTEGER NOT NULL);
            INSERT OR IGNORE INTO gallery_sections (id,name,visible) VALUES
                ('sfw','All media',1),('nsfw','NSFW',1),('comics','Comics',1);
            CREATE TABLE IF NOT EXISTS gallery_private_albums (album_id TEXT PRIMARY KEY, folder TEXT NOT NULL);
            """, tx);
        command.ExecuteNonQuery();
        using var column = Command("SELECT COUNT(*) FROM pragma_table_info('gallery_sections') WHERE name='is_private'", tx);
        if (Convert.ToInt64(column.ExecuteScalar()) == 0)
        {
            using var migrate = Command("""
                ALTER TABLE gallery_sections ADD COLUMN is_private INTEGER NOT NULL DEFAULT 1;
                UPDATE gallery_sections SET is_private=0 WHERE id='sfw';
                """, tx);
            migrate.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public IReadOnlyList<GallerySection> GetSections(bool publicOnly = false)
    {
        lock (gate)
        {
            using var query = Command("SELECT id,name,visible,is_private FROM gallery_sections WHERE $all OR is_private=0 ORDER BY rowid",
                null, ("$all", !publicOnly));
            using var reader = query.ExecuteReader();
            var sections = new List<GallerySection>();
            while (reader.Read()) sections.Add(new(reader.GetString(0), reader.GetString(1), reader.GetBoolean(2), reader.GetBoolean(3)));
            return sections;
        }
    }

    public GallerySection SaveSection(string? id, SectionSettings settings)
    {
        string name = settings.Name?.Trim() ?? "";
        if (name.Length is < 1 or > 80 || name.Any(char.IsControl))
            throw new ArgumentException("Enter a section name of 1–80 characters.");
        lock (gate)
        {
            var current = GetSections();
            var existing = current.FirstOrDefault(s => s.Id == id);
            if (id is not null && existing is null)
                throw new KeyNotFoundException("Section not found.");
            if (current.Any(s => s.Id != id && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("A section already uses this name.");
            var section = new GallerySection(id ?? Guid.NewGuid().ToString("N"), name, settings.Visible,
                settings.IsPrivate ?? existing?.IsPrivate ?? true);
            using var save = Command("""
                INSERT INTO gallery_sections(id,name,visible,is_private) VALUES($id,$name,$visible,$private)
                ON CONFLICT(id) DO UPDATE SET name=excluded.name,visible=excluded.visible,is_private=excluded.is_private
                """, null, ("$id", section.Id), ("$name", section.Name), ("$visible", section.Visible), ("$private", section.IsPrivate));
            save.ExecuteNonQuery();
            revision++;
            return section;
        }
    }
}
