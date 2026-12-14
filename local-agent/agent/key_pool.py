"""Configured-key failover with persistent cooldowns; never logs credentials."""
import hashlib
import json
import os
import sqlite3
import time
from pathlib import Path

def configured_keys():
    values=[os.getenv('GEMINI_API_KEY','')]
    try:
        extra=json.loads(os.getenv('GEMINI_FALLBACK_API_KEYS','[]'))
        if isinstance(extra,list):values.extend(k for k in extra if isinstance(k,str))
    except ValueError:pass
    return list(dict.fromkeys(k.strip() for k in values if isinstance(k,str) and k.strip()))[:8]

def usage_path():
    default = str(Path(__file__).resolve().parents[2] / '.local-agent' / 'rag-usage.sqlite3') if os.name == 'nt' else '/data/rag-usage.sqlite3'
    return os.getenv('RAG_USAGE_PATH', default)

def key_id(key):return hashlib.sha256(key.encode()).hexdigest()

def available_keys():
    path=usage_path();Path(path).parent.mkdir(parents=True,exist_ok=True)
    with sqlite3.connect(path,timeout=2) as db:
        db.execute('CREATE TABLE IF NOT EXISTS contact_key_cooldown (key_hash TEXT PRIMARY KEY, until REAL NOT NULL)')
        blocked={row[0] for row in db.execute('SELECT key_hash FROM contact_key_cooldown WHERE until>?',(time.time(),))}
    return [key for key in configured_keys() if key_id(key) not in blocked]

def cool_down(key,seconds=3600):
    with sqlite3.connect(usage_path(),timeout=2) as db:
        db.execute('CREATE TABLE IF NOT EXISTS contact_key_cooldown (key_hash TEXT PRIMARY KEY, until REAL NOT NULL)')
        db.execute('INSERT INTO contact_key_cooldown VALUES (?,?) ON CONFLICT(key_hash) DO UPDATE SET until=excluded.until',(key_id(key),time.time()+seconds))
