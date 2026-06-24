FROM quay.io/keycloak/keycloak:26.5.7

USER root

COPY themes/director /opt/keycloak/themes/director
COPY providers/*.jar /opt/keycloak/providers/
COPY import/*.json /opt/keycloak/data/import/
COPY entrypoint.sh /opt/keycloak/bin/entrypoint.sh

RUN chown -R keycloak:root /opt/keycloak/themes/director /opt/keycloak/providers /opt/keycloak/data/import /opt/keycloak/bin/entrypoint.sh && \
    chmod +x /opt/keycloak/bin/entrypoint.sh

USER keycloak

ENTRYPOINT ["/opt/keycloak/bin/entrypoint.sh"]
