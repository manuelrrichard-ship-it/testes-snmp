BEGIN;
CREATE TABLE IF NOT EXISTS ngs.central_ativa(
    id integer PRIMARY KEY CHECK(id=1),
    no text NOT NULL CHECK(length(no) BETWEEN 1 AND 64),
    revisao bigint NOT NULL,
    instante timestamptz NOT NULL DEFAULT clock_timestamp(),
    estados jsonb NOT NULL CHECK(jsonb_typeof(estados)='array' AND jsonb_array_length(estados)<=2048),
    informacao text NOT NULL
);
REVOKE ALL ON ngs.central_ativa FROM PUBLIC;
GRANT SELECT,INSERT,UPDATE ON ngs.central_ativa TO ngs_app;
CREATE TABLE IF NOT EXISTS ngs.auditoria_api(
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY, instante timestamptz NOT NULL DEFAULT clock_timestamp(),
    operador text NOT NULL, acao text NOT NULL, alvo text NOT NULL, origem inet NOT NULL
);
REVOKE ALL ON ngs.auditoria_api FROM PUBLIC;
GRANT SELECT,INSERT(operador,acao,alvo,origem) ON ngs.auditoria_api TO ngs_app;
CREATE TABLE IF NOT EXISTS ngs.entradas_externas(
    pop text NOT NULL CHECK(pop ~ '^[a-z0-9_]{1,40}$'),sensor text NOT NULL CHECK(sensor ~ '^[A-Za-z0-9._-]{1,96}$'),
    instante timestamptz NOT NULL DEFAULT clock_timestamp(),valor double precision NOT NULL,
    origem text NOT NULL,PRIMARY KEY(pop,sensor)
);
ALTER TABLE ngs.entradas_externas ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS entradas_aplicacao ON ngs.entradas_externas;
CREATE POLICY entradas_aplicacao ON ngs.entradas_externas TO ngs_app USING(current_user='ngs_app');
DROP POLICY IF EXISTS entradas_sonda ON ngs.entradas_externas;
CREATE POLICY entradas_sonda ON ngs.entradas_externas FOR SELECT TO ngs_coletor USING(current_user='ngs_pop_'||pop);
GRANT SELECT,INSERT,UPDATE ON ngs.entradas_externas TO ngs_app;
GRANT SELECT ON ngs.entradas_externas TO ngs_coletor;
COMMIT;
