BEGIN;
ALTER TABLE ngs.ciclos_pop ADD COLUMN IF NOT EXISTS reenviado boolean NOT NULL DEFAULT false;
GRANT INSERT (instante,reenviado) ON ngs.ciclos_pop TO ngs_app,ngs_coletor;
DROP POLICY IF EXISTS janela_coleta ON ngs.ciclos_pop;
CREATE POLICY janela_coleta ON ngs.ciclos_pop AS RESTRICTIVE FOR INSERT TO ngs_app,ngs_coletor
    WITH CHECK (instante BETWEEN clock_timestamp()-interval '31 days' AND clock_timestamp()+interval '10 seconds');
CREATE TABLE IF NOT EXISTS ngs.politicas_pop (
    pop text NOT NULL CHECK(pop ~ '^[a-z0-9_]{1,40}$'),
    sensor text NOT NULL CHECK(sensor ~ '^[A-Za-z0-9._-]{1,96}$'),
    documento jsonb NOT NULL CHECK(jsonb_typeof(documento)='object' AND octet_length(documento::text)<4096),
    PRIMARY KEY(pop,sensor)
);
CREATE TABLE IF NOT EXISTS ngs.resumos_pop (
    pop text NOT NULL CHECK(pop ~ '^[a-z0-9_]{1,40}$'),
    dia date NOT NULL,
    itens jsonb NOT NULL CHECK(jsonb_typeof(itens)='array' AND jsonb_array_length(itens)<=4096 AND octet_length(itens::text)<=2097152),
    PRIMARY KEY(pop,dia)
);
ALTER TABLE ngs.politicas_pop ENABLE ROW LEVEL SECURITY;
ALTER TABLE ngs.resumos_pop ENABLE ROW LEVEL SECURITY;
GRANT SELECT,INSERT,UPDATE,DELETE ON ngs.politicas_pop,ngs.resumos_pop TO ngs_app;
GRANT SELECT ON ngs.politicas_pop TO ngs_coletor;
GRANT SELECT,INSERT,UPDATE ON ngs.resumos_pop TO ngs_coletor;
DROP POLICY IF EXISTS noc_politicas ON ngs.politicas_pop;
CREATE POLICY noc_politicas ON ngs.politicas_pop TO ngs_app USING(current_user='ngs_app');
DROP POLICY IF EXISTS pop_politicas ON ngs.politicas_pop;
CREATE POLICY pop_politicas ON ngs.politicas_pop FOR SELECT TO ngs_coletor USING(current_user='ngs_pop_'||pop);
DROP POLICY IF EXISTS noc_resumos ON ngs.resumos_pop;
CREATE POLICY noc_resumos ON ngs.resumos_pop TO ngs_app USING(current_user='ngs_app');
DROP POLICY IF EXISTS pop_resumos ON ngs.resumos_pop;
CREATE POLICY pop_resumos ON ngs.resumos_pop TO ngs_coletor USING(current_user='ngs_pop_'||pop)
    WITH CHECK(current_user='ngs_pop_'||pop AND dia BETWEEN (now() AT TIME ZONE 'UTC')::date-31 AND (now() AT TIME ZONE 'UTC')::date);
COMMIT;
