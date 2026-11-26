using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helios.Modules.Document.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RichTextContent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Von Hand: Die Spalten führen ab jetzt formatierten Text (docs/druck/formatierte-texte.md).
            // Der bisherige reine Text wird je Zeile ein Absatz; die Zeichen &, < und > werden maskiert.
            // Die Änderungsstempel bleiben unberührt, damit die Übernahme die Zeile weiter als unverändert erkennt.
            // Die Bedingung am Schluss macht die Umwandlung wiederholbar: Bereits formatierter Text bleibt stehen.
            migrationBuilder.Sql("UPDATE document.text_blocks SET text = '<p>' || replace(replace(replace(replace(replace(replace(text, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE text <> '' AND text NOT LIKE '<p>%' AND text NOT LIKE '<ul>%' AND text NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.text_blocks SET text_fr = '<p>' || replace(replace(replace(replace(replace(replace(text_fr, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE text_fr <> '' AND text_fr NOT LIKE '<p>%' AND text_fr NOT LIKE '<ul>%' AND text_fr NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.text_blocks SET text_it = '<p>' || replace(replace(replace(replace(replace(replace(text_it, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE text_it <> '' AND text_it NOT LIKE '<p>%' AND text_it NOT LIKE '<ul>%' AND text_it NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.text_blocks SET text_en = '<p>' || replace(replace(replace(replace(replace(replace(text_en, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE text_en <> '' AND text_en NOT LIKE '<p>%' AND text_en NOT LIKE '<ul>%' AND text_en NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET body = '<p>' || replace(replace(replace(replace(replace(replace(body, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE body <> '' AND body NOT LIKE '<p>%' AND body NOT LIKE '<ul>%' AND body NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET body_fr = '<p>' || replace(replace(replace(replace(replace(replace(body_fr, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE body_fr <> '' AND body_fr NOT LIKE '<p>%' AND body_fr NOT LIKE '<ul>%' AND body_fr NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET body_it = '<p>' || replace(replace(replace(replace(replace(replace(body_it, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE body_it <> '' AND body_it NOT LIKE '<p>%' AND body_it NOT LIKE '<ul>%' AND body_it NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET body_en = '<p>' || replace(replace(replace(replace(replace(replace(body_en, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE body_en <> '' AND body_en NOT LIKE '<p>%' AND body_en NOT LIKE '<ul>%' AND body_en NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET advertisement = '<p>' || replace(replace(replace(replace(replace(replace(advertisement, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE advertisement <> '' AND advertisement NOT LIKE '<p>%' AND advertisement NOT LIKE '<ul>%' AND advertisement NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET advertisement_fr = '<p>' || replace(replace(replace(replace(replace(replace(advertisement_fr, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE advertisement_fr <> '' AND advertisement_fr NOT LIKE '<p>%' AND advertisement_fr NOT LIKE '<ul>%' AND advertisement_fr NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET advertisement_it = '<p>' || replace(replace(replace(replace(replace(replace(advertisement_it, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE advertisement_it <> '' AND advertisement_it NOT LIKE '<p>%' AND advertisement_it NOT LIKE '<ul>%' AND advertisement_it NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET advertisement_en = '<p>' || replace(replace(replace(replace(replace(replace(advertisement_en, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE advertisement_en <> '' AND advertisement_en NOT LIKE '<p>%' AND advertisement_en NOT LIKE '<ul>%' AND advertisement_en NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET footer = '<p>' || replace(replace(replace(replace(replace(replace(footer, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE footer <> '' AND footer NOT LIKE '<p>%' AND footer NOT LIKE '<ul>%' AND footer NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET footer_fr = '<p>' || replace(replace(replace(replace(replace(replace(footer_fr, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE footer_fr <> '' AND footer_fr NOT LIKE '<p>%' AND footer_fr NOT LIKE '<ul>%' AND footer_fr NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET footer_it = '<p>' || replace(replace(replace(replace(replace(replace(footer_it, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE footer_it <> '' AND footer_it NOT LIKE '<p>%' AND footer_it NOT LIKE '<ul>%' AND footer_it NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET footer_en = '<p>' || replace(replace(replace(replace(replace(replace(footer_en, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE footer_en <> '' AND footer_en NOT LIKE '<p>%' AND footer_en NOT LIKE '<ul>%' AND footer_en NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET closing = '<p>' || replace(replace(replace(replace(replace(replace(closing, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE closing <> '' AND closing NOT LIKE '<p>%' AND closing NOT LIKE '<ul>%' AND closing NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET closing_fr = '<p>' || replace(replace(replace(replace(replace(replace(closing_fr, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE closing_fr <> '' AND closing_fr NOT LIKE '<p>%' AND closing_fr NOT LIKE '<ul>%' AND closing_fr NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET closing_it = '<p>' || replace(replace(replace(replace(replace(replace(closing_it, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE closing_it <> '' AND closing_it NOT LIKE '<p>%' AND closing_it NOT LIKE '<ul>%' AND closing_it NOT LIKE '<ol>%';");
            migrationBuilder.Sql("UPDATE document.templates SET closing_en = '<p>' || replace(replace(replace(replace(replace(replace(closing_en, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'), chr(13) || chr(10), chr(10)), chr(13), chr(10)), chr(10), '</p><p>') || '</p>' WHERE closing_en <> '' AND closing_en NOT LIKE '<p>%' AND closing_en NOT LIKE '<ul>%' AND closing_en NOT LIKE '<ol>%';");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nicht umkehrbar: Aus formatiertem Text lässt sich der frühere reine Text nicht eindeutig zurückgewinnen.

        }
    }
}
