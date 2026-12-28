BEGIN;
CREATE TABLE IF NOT EXISTS ngs.nos_coleta (
    pop text NOT NULL CHECK(pop ~ '^[a-z0-9_]{1,40}$'),
    no text NOT NULL CHECK(length(no) BETWEEN 1 AND 64),
    titular boolean NOT NULL, intervalo integer NOT NULL CHECK(intervalo BETWEEN 15 AND 3600),
    sensores integer NOT NULL CHECK(sensores BETWEEN 1 AND 256), pendencias integer NOT NULL CHECK(pendencias>=0),
    versao text NOT NULL CHECK(length(versao)<=80), instante timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY(pop,no)
);
ALTER TABLE ngs.nos_coleta ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON ngs.nos_coleta FROM PUBLIC;
GRANT SELECT,INSERT,UPDATE ON ngs.nos_coleta TO ngs_app,ngs_coletor;
GRANT DELETE ON ngs.nos_coleta TO ngs_app;
DROP POLICY IF EXISTS nos_admin ON ngs.nos_coleta;
CREATE POLICY nos_admin ON ngs.nos_coleta TO ngs_app USING(current_user='ngs_app');
DROP POLICY IF EXISTS nos_sonda ON ngs.nos_coleta;
CREATE POLICY nos_sonda ON ngs.nos_coleta TO ngs_coletor USING(current_user='ngs_pop_'||pop)
    WITH CHECK(current_user='ngs_pop_'||pop AND instante BETWEEN clock_timestamp()-interval '30 seconds' AND clock_timestamp()+interval '2 seconds');
CREATE TABLE IF NOT EXISTS ngs.resumo_fluxos (
    id integer PRIMARY KEY CHECK(id=1), instante timestamptz NOT NULL DEFAULT clock_timestamp(),
    resumo jsonb NOT NULL CHECK(jsonb_typeof(resumo)='object')
);
REVOKE ALL ON ngs.resumo_fluxos FROM PUBLIC;
GRANT SELECT,INSERT,UPDATE,DELETE ON ngs.resumo_fluxos TO ngs_app;
COMMIT;
