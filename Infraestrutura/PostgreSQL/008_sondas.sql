BEGIN;
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname='ngs_coletor') THEN
        CREATE ROLE ngs_coletor NOLOGIN;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname='ngs_painel') THEN
        CREATE ROLE ngs_painel NOLOGIN;
    END IF;
END $$;
CREATE TABLE IF NOT EXISTS ngs.ciclos_pop (
    pop text NOT NULL CHECK (pop ~ '^[a-z0-9_]{1,40}$'),
    instante timestamptz NOT NULL DEFAULT clock_timestamp(),
    no text NOT NULL CHECK (length(no) BETWEEN 1 AND 64),
    intervalo integer NOT NULL CHECK (intervalo BETWEEN 15 AND 3600),
    leituras jsonb NOT NULL CHECK (jsonb_typeof(leituras) = 'array' AND jsonb_array_length(leituras) BETWEEN 1 AND 256 AND octet_length(leituras::text) <= 262144),
    PRIMARY KEY (pop,instante)
);
ALTER TABLE ngs.ciclos_pop ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS painel_pop ON ngs.ciclos_pop;
CREATE POLICY painel_pop ON ngs.ciclos_pop FOR SELECT TO ngs_painel
    USING (current_user = 'ngs_leitor_' || pop);
GRANT USAGE ON SCHEMA ngs TO ngs_painel;
GRANT SELECT ON ngs.ciclos_pop TO ngs_painel;
DROP POLICY IF EXISTS leitura_noc ON ngs.ciclos_pop;
DROP POLICY IF EXISTS gravar_pop ON ngs.ciclos_pop;
DROP POLICY IF EXISTS limpeza_pop ON ngs.ciclos_pop;
CREATE POLICY leitura_noc ON ngs.ciclos_pop FOR SELECT TO ngs_app,ngs_coletor
    USING (current_user = 'ngs_app' OR current_user = 'ngs_pop_' || pop);
CREATE POLICY gravar_pop ON ngs.ciclos_pop FOR INSERT TO ngs_app,ngs_coletor
    WITH CHECK ((current_user = 'ngs_app' AND pop='local') OR (pop <> 'local' AND current_user = 'ngs_pop_' || pop));
CREATE POLICY limpeza_pop ON ngs.ciclos_pop FOR DELETE TO ngs_app,ngs_coletor
    USING (instante < now() - interval '31 days' AND (current_user = 'ngs_app' OR current_user = 'ngs_pop_' || pop));
GRANT USAGE ON SCHEMA ngs TO ngs_coletor;
GRANT SELECT, INSERT (pop,no,intervalo,leituras), DELETE ON ngs.ciclos_pop TO ngs_app,ngs_coletor;
COMMIT;
