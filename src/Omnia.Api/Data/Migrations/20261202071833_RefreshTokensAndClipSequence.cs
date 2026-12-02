            // Adding an identity column assigns values in physical order. Re-number the existing
            // rows by CreatedAt so the timeline survives the upgrade, then advance the sequence.
            migrationBuilder.Sql(
                """
                WITH ordered AS (
                    SELECT "Id", row_number() OVER (ORDER BY "CreatedAt", "Id") AS rn
                    FROM "Clips"
                )
                UPDATE "Clips" c
                SET "Sequence" = ordered.rn
                FROM ordered
                WHERE c."Id" = ordered."Id";

                SELECT setval(
                    pg_get_serial_sequence('"Clips"', 'Sequence'),
                    COALESCE((SELECT MAX("Sequence") FROM "Clips"), 1),
                    (SELECT COUNT(*) > 0 FROM "Clips"));
                """);
