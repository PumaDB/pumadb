"""Validate lossless references to repeated large SQL trace payloads."""
import json
import re


class SqlDetails:
    def __init__(self):
        self.kinds = []
        self.references = 0

    def observe(self, row):
        if row['kind'] not in ('sql-start', 'sql-end', 'typed-row'):
            return
        detail = row['detail']
        if '"retainedSqlDetail' not in detail:
            return
        value = json.loads(detail)
        if 'retainedSqlDetailId' in value:
            identity = value['retainedSqlDetailId']
            assert type(identity) is int and identity == len(self.kinds)+1 and len(value)>1, 'Invalid SQL payload definition'
            assert 'retainedSqlDetailRef' not in value
            assert row['kind'] == 'sql-start' and set(value) == {
                'call', 'connection', 'sql', 'sqlHex', 'parameters', 'retainedSqlDetailId'}, 'Missing full SQL payload'
            assert type(value['call']) is int and value['call'] > 0
            assert isinstance(value['connection'], str) and value['connection']
            assert isinstance(value['sql'], str) and isinstance(value['parameters'], list)
            assert isinstance(value['sqlHex'], str) and re.fullmatch(r'(?:[0-9A-Fa-f]{2})*', value['sqlHex'])
            self.kinds.append(row['kind'])
        elif 'retainedSqlDetailRef' in value:
            identity = value['retainedSqlDetailRef']
            assert type(identity) is int and set(value) == {'call', 'retainedSqlDetailRef'}, 'Invalid SQL payload reference'
            assert type(value['call']) is int and value['call']>0, 'Missing SQL call identity'
            assert 0 < identity <= len(self.kinds) and self.kinds[identity-1] == row['kind'], 'Missing or wrong-kind SQL payload definition'
            self.references += 1
