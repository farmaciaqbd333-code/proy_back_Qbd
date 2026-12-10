-- ==========================================================
-- ÓRDENES DE COMPRA: CANTIDADES CON 3 DECIMALES
-- Antes la cantidad guardaba solo 2 decimales (0.005 KG quedaba como 0.01).
-- El backend también lo hace solo al arrancar (DatabaseStartupMigrator).
-- Es idempotente: solo amplía las columnas con menos de 3 decimales.
-- ==========================================================

DO $$
DECLARE r record;
BEGIN
    FOR r IN
        SELECT table_name, column_name, numeric_precision, numeric_scale
        FROM information_schema.columns
        WHERE table_schema = current_schema()
          AND table_name IN ('compra_insumo', 'compra_empaque', 'compra_economato')
          AND column_name IN ('cantidad_solicitada', 'cantidad_recibida')
          AND data_type = 'numeric'
          AND numeric_scale IS NOT NULL
          AND numeric_scale < 3
    LOOP
        EXECUTE format('ALTER TABLE %I ALTER COLUMN %I TYPE numeric(%s,3)',
            r.table_name, r.column_name,
            GREATEST(r.numeric_precision - r.numeric_scale + 3, 18));
    END LOOP;
END $$;

-- Comprobar:
-- SELECT table_name, column_name, numeric_precision, numeric_scale
-- FROM information_schema.columns
-- WHERE table_name IN ('compra_insumo', 'compra_empaque', 'compra_economato')
--   AND column_name IN ('cantidad_solicitada', 'cantidad_recibida');
