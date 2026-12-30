BEGIN;

CREATE TABLE IF NOT EXISTS ngs.historico_diario_pop (
    pop text NOT NULL CHECK(pop ~ '^[a-z0-9_]{1,40}$'),
    sensor text NOT NULL CHECK(sensor ~ '^[A-Za-z0-9._-]{1,96}$'),
    dia date NOT NULL,
    tipo text NOT NULL CHECK(length(tipo) BETWEEN 1 AND 128),
    unidade text NOT NULL CHECK(length(unidade)<=24),
    registros bigint NOT NULL CHECK(registros>0),
    amostras bigint NOT NULL CHECK(amostras BETWEEN 0 AND registros),
    soma numeric NOT NULL,
    minimo numeric,
    maximo numeric,
    ok bigint NOT NULL,
    aviso bigint NOT NULL,
    critico bigint NOT NULL,
    indisponivel bigint NOT NULL,
    dependente bigint NOT NULL,
    pausado bigint NOT NULL,
    PRIMARY KEY(pop,sensor,dia,tipo,unidade)
);
ALTER TABLE ngs.historico_diario_pop ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON ngs.historico_diario_pop FROM PUBLIC,ngs_coletor,ngs_app,ngs_painel;
GRANT SELECT,INSERT,UPDATE ON ngs.historico_diario_pop TO ngs_coletor,ngs_app;
DROP POLICY IF EXISTS historico_diario_pop_app ON ngs.historico_diario_pop;
CREATE POLICY historico_diario_pop_app ON ngs.historico_diario_pop TO ngs_app
    USING(current_user='ngs_app') WITH CHECK(current_user='ngs_app');
DROP POLICY IF EXISTS historico_diario_pop_coletor ON ngs.historico_diario_pop;
CREATE POLICY historico_diario_pop_coletor ON ngs.historico_diario_pop TO ngs_coletor
    USING(current_user='ngs_pop_'||pop) WITH CHECK(current_user='ngs_pop_'||pop);

CREATE TABLE IF NOT EXISTS ngs.historico_diario_noc (
    sensor_id uuid NOT NULL,
    dia date NOT NULL,
    unidade text NOT NULL CHECK(length(unidade)<=128),
    amostras bigint NOT NULL CHECK(amostras>0),
    soma numeric NOT NULL,
    minimo numeric NOT NULL,
    maximo numeric NOT NULL,
    PRIMARY KEY(sensor_id,dia,unidade)
);
ALTER TABLE ngs.historico_diario_noc ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON ngs.historico_diario_noc FROM PUBLIC,ngs_coletor,ngs_app,ngs_painel;
GRANT SELECT,INSERT,UPDATE ON ngs.historico_diario_noc TO ngs_app;
DROP POLICY IF EXISTS historico_diario_noc_app ON ngs.historico_diario_noc;
CREATE POLICY historico_diario_noc_app ON ngs.historico_diario_noc TO ngs_app
    USING(current_user='ngs_app') WITH CHECK(current_user='ngs_app');

CREATE OR REPLACE FUNCTION ngs.leituras_validas_para_diario(leituras jsonb)
    RETURNS TABLE(sensor text,tipo text,unidade text,estado text,valor numeric)
    LANGUAGE sql IMMUTABLE SECURITY INVOKER SET search_path=pg_catalog,ngs AS $$
    WITH campos AS (
        SELECT j->>'id' AS sensor,j->>'tipo' AS tipo,j->>'unidade' AS unidade,
               j->>'estado' AS estado, CASE WHEN jsonb_typeof(j->'valor')='number'
                       THEN (j->>'valor')::numeric END AS numero,ord
        FROM jsonb_array_elements(leituras) WITH ORDINALITY AS l(j,ord)
        WHERE jsonb_typeof(j->'id')='string' AND jsonb_typeof(j->'tipo')='string'
            AND jsonb_typeof(j->'unidade')='string'
    )
    SELECT DISTINCT ON(c.sensor) c.sensor,c.tipo,c.unidade,c.estado,
        CASE WHEN c.estado IN ('OK','Aviso','Crítico') AND abs(c.numero)<=1.7976931348623157e308::numeric
            THEN c.numero END
    FROM campos c
    WHERE c.sensor ~ '^[A-Za-z0-9._-]{1,96}$' AND length(c.tipo) BETWEEN 1 AND 128
        AND length(c.unidade)<=24 AND c.estado IN ('OK','Aviso','Crítico','Sem dados','Dependente','Pausado')
    ORDER BY c.sensor,c.ord
$$;
REVOKE ALL ON FUNCTION ngs.leituras_validas_para_diario(jsonb) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ngs.leituras_validas_para_diario(jsonb) TO ngs_app,ngs_coletor;

CREATE OR REPLACE FUNCTION ngs.arquivar_diario_pop() RETURNS trigger
    LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,ngs AS $$
BEGIN
    INSERT INTO ngs.historico_diario_pop(pop,sensor,dia,tipo,unidade,registros,amostras,soma,minimo,maximo,
        ok,aviso,critico,indisponivel,dependente,pausado)
    SELECT c.pop,l.sensor,(c.instante AT TIME ZONE 'UTC')::date,l.tipo,l.unidade,
        count(*),count(l.valor),coalesce(sum(l.valor),0),min(l.valor),max(l.valor),
        count(*) FILTER(WHERE l.estado='OK'),count(*) FILTER(WHERE l.estado='Aviso'),
        count(*) FILTER(WHERE l.estado='Crítico'),count(*) FILTER(WHERE l.estado='Sem dados'),
        count(*) FILTER(WHERE l.estado='Dependente'),count(*) FILTER(WHERE l.estado='Pausado')
    FROM removidos c CROSS JOIN LATERAL ngs.leituras_validas_para_diario(c.leituras) l
    GROUP BY 1,2,3,4,5 ORDER BY 1,2,3,4,5
    ON CONFLICT(pop,sensor,dia,tipo,unidade) DO UPDATE SET
        registros=ngs.historico_diario_pop.registros+excluded.registros,
        amostras=ngs.historico_diario_pop.amostras+excluded.amostras,
        soma=ngs.historico_diario_pop.soma+excluded.soma,
        minimo=least(ngs.historico_diario_pop.minimo,excluded.minimo),
        maximo=greatest(ngs.historico_diario_pop.maximo,excluded.maximo),
        ok=ngs.historico_diario_pop.ok+excluded.ok,
        aviso=ngs.historico_diario_pop.aviso+excluded.aviso,
        critico=ngs.historico_diario_pop.critico+excluded.critico,
        indisponivel=ngs.historico_diario_pop.indisponivel+excluded.indisponivel,
        dependente=ngs.historico_diario_pop.dependente+excluded.dependente,
        pausado=ngs.historico_diario_pop.pausado+excluded.pausado;
    RETURN NULL;
END;
$$;
REVOKE ALL ON FUNCTION ngs.arquivar_diario_pop() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ngs.arquivar_diario_pop() TO ngs_app,ngs_coletor;
DROP TRIGGER IF EXISTS consolidar_diario_pop ON ngs.ciclos_pop;
CREATE TRIGGER consolidar_diario_pop AFTER DELETE ON ngs.ciclos_pop
    REFERENCING OLD TABLE AS removidos FOR EACH STATEMENT
    EXECUTE FUNCTION ngs.arquivar_diario_pop();

CREATE OR REPLACE FUNCTION ngs.arquivar_diario_noc() RETURNS trigger
    LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,ngs AS $$
BEGIN
    INSERT INTO ngs.historico_diario_noc(sensor_id,dia,unidade,amostras,soma,minimo,maximo)
    SELECT sensor_id,(coletado_em AT TIME ZONE 'UTC')::date,unidade,count(*),sum(valor),min(valor),max(valor)
    FROM (
        SELECT DISTINCT ON(sensor_id,coletado_em) sensor_id,coletado_em,valor::text::numeric AS valor,
            documento->>'unidade' AS unidade
        FROM removidos_noc
        WHERE documento->>'qualidadeValida'='true' AND documento->>'dadosSimulados'='false'
            AND length(documento->>'unidade')<=128
        ORDER BY sensor_id,coletado_em,origem
    ) a
    GROUP BY 1,2,3 ORDER BY 1,2,3
    ON CONFLICT(sensor_id,dia,unidade) DO UPDATE SET
        amostras=ngs.historico_diario_noc.amostras+excluded.amostras,
        soma=ngs.historico_diario_noc.soma+excluded.soma,
        minimo=least(ngs.historico_diario_noc.minimo,excluded.minimo),
        maximo=greatest(ngs.historico_diario_noc.maximo,excluded.maximo);
    RETURN NULL;
END;
$$;
REVOKE ALL ON FUNCTION ngs.arquivar_diario_noc() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION ngs.arquivar_diario_noc() TO ngs_app;
DROP TRIGGER IF EXISTS consolidar_diario_noc ON ngs.leituras_sensores;
CREATE TRIGGER consolidar_diario_noc AFTER DELETE ON ngs.leituras_sensores
    REFERENCING OLD TABLE AS removidos_noc FOR EACH STATEMENT
    EXECUTE FUNCTION ngs.arquivar_diario_noc();
COMMIT;
