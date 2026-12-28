BEGIN;

-- A mesma transação que publica um plano guarda a revisão publicada.
CREATE TABLE IF NOT EXISTS ngs.historico_planos_pop (
    pop text NOT NULL CHECK(pop ~ '^[a-z0-9_]{1,40}$'),
    revisao bigint NOT NULL CHECK(revisao>0),
    documento jsonb NOT NULL CHECK(jsonb_typeof(documento) IN ('object','null') AND octet_length(documento::text)<=1048576),
    publicado timestamptz NOT NULL,
    PRIMARY KEY(pop,revisao)
);
ALTER TABLE ngs.historico_planos_pop ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON ngs.historico_planos_pop FROM PUBLIC, ngs_coletor, ngs_app;
GRANT SELECT,INSERT ON ngs.historico_planos_pop TO ngs_app;
DROP POLICY IF EXISTS historico_planos_admin ON ngs.historico_planos_pop;
CREATE POLICY historico_planos_admin ON ngs.historico_planos_pop TO ngs_app
    USING(current_user='ngs_app') WITH CHECK(current_user='ngs_app');

CREATE OR REPLACE FUNCTION ngs.registrar_revisao_plano() RETURNS trigger
    LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,ngs AS $$
BEGIN
    INSERT INTO ngs.historico_planos_pop(pop,revisao,documento,publicado)
        VALUES(NEW.pop,NEW.revisao,NEW.documento,NEW.atualizado);
    RETURN NEW;
END;
$$;
REVOKE ALL ON FUNCTION ngs.registrar_revisao_plano() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ngs.registrar_revisao_plano() TO ngs_app;

LOCK TABLE ngs.planos_pop IN SHARE ROW EXCLUSIVE MODE;
INSERT INTO ngs.historico_planos_pop(pop,revisao,documento,publicado)
    SELECT pop,revisao,documento,atualizado FROM ngs.planos_pop ON CONFLICT DO NOTHING;
DROP TRIGGER IF EXISTS registrar_revisao_plano ON ngs.planos_pop;
CREATE TRIGGER registrar_revisao_plano AFTER INSERT OR UPDATE ON ngs.planos_pop
    FOR EACH ROW EXECUTE FUNCTION ngs.registrar_revisao_plano();
COMMIT;
