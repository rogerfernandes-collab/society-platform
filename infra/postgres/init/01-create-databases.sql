CREATE ROLE society_control_plane LOGIN PASSWORD 'local-control-plane-only';
CREATE ROLE society_accounting LOGIN PASSWORD 'local-accounting-only';

CREATE DATABASE society_control_plane OWNER society_control_plane;
CREATE DATABASE society_accounting OWNER society_accounting;
