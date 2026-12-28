BEGIN;
CREATE TABLE IF NOT EXISTS ngs.planos_pop (
    pop text PRIMARY KEY CHECK(pop ~ '^[a-z0-9_]{1,40}$'),
    revisao bigint NOT NULL CHECK(revisao>0),
    documento jsonb NOT NULL CHECK(jsonb_typeof(documento) IN ('object','null') AND octet_length(documento::text)<=1048576),
    atualizado timestamptz NOT NULL DEFAULT clock_timestamp()
);
ALTER TABLE ngs.planos_pop ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON ngs.planos_pop FROM PUBLIC;
GRANT SELECT,INSERT,UPDATE ON ngs.planos_pop TO ngs_app;
GRANT SELECT ON ngs.planos_pop TO ngs_coletor;
DROP POLICY IF EXISTS planos_admin ON ngs.planos_pop;
CREATE POLICY planos_admin ON ngs.planos_pop TO ngs_app USING(current_user='ngs_app');
DROP POLICY IF EXISTS planos_coletor ON ngs.planos_pop;
CREATE POLICY planos_coletor ON ngs.planos_pop FOR SELECT TO ngs_coletor USING(current_user='ngs_pop_'||pop);
ALTER TABLE ngs.nos_coleta ADD COLUMN IF NOT EXISTS revisao_aplicada bigint NOT NULL DEFAULT 0;
ALTER TABLE ngs.nos_coleta ADD COLUMN IF NOT EXISTS revisao_disponivel bigint NOT NULL DEFAULT 0;
ALTER TABLE ngs.nos_coleta ADD COLUMN IF NOT EXISTS estado_plano text NOT NULL DEFAULT 'local';
COMMIT;
