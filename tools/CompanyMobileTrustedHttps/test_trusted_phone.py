import io
import json
import unittest
from email.message import Message
from types import SimpleNamespace
from unittest.mock import Mock, patch

import trusted_phone as phone


BOOKING = '10000000-0000-4000-8000-000000000001'
OTHER = '20000000-0000-4000-8000-000000000002'
ALBUM = 'a' * 36
BOOKINGS = '/v1/schedule/bookings'
SELECTION = '/v1/client/selection/' + ALBUM


class TrustedPhoneTests(unittest.TestCase):
    def setUp(self):
        self.cfg = dict(selection=dict(id=ALBUM, token='a' * 64), schedule=dict(id=BOOKING, token='b' * 64),
                        interactive=False, origin='https://demo.example.invalid:8443',
                        selectionPort=17001, schedulePort=17002, listenPort=17003, httpsPort=8443,
                        tailscale='unused-test-binary', node='demo', tailnetSuffix='example.ts.net')

    def handler(self, method, path):
        handler = object.__new__(phone.CustomerBridge)
        handler.server = SimpleNamespace(config=self.cfg)
        handler.command, handler.path = method, path
        handler.headers, handler.rfile, handler.reply = Message(), io.BytesIO(), Mock()
        return handler

    def test_denied_requests_never_reach_a_backend(self):
        with patch.object(phone.http.client, 'HTTPConnection') as connect:
            for method, path in [('GET', BOOKINGS + '/' + OTHER), ('GET', '/s/' + 'c' * 36),
                                 ('GET', '/v1/schedule/devices'), ('GET', '/v1/selection-projects'),
                                 ('PUT', BOOKINGS + '/' + BOOKING), ('POST', SELECTION + '/confirm')]:
                with self.subTest(method=method, path=path):
                    handler = self.handler(method, path)
                    handler.proxy()
                    self.assertEqual(404, handler.reply.call_args.args[0])
            connect.assert_not_called()

    def test_calendar_grant_from_different_invite_is_rejected(self):
        with patch.object(phone.http.client, 'HTTPConnection') as connect:
            for token in ('', self.cfg['selection']['token']):
                handler = self.handler('GET', BOOKINGS + '/' + BOOKING)
                if token:
                    handler.headers['Authorization'] = 'Bearer ' + token
                handler.proxy()
                self.assertEqual(401, handler.reply.call_args.args[0])
            connect.assert_not_called()

    def test_authenticated_calendar_list_only_returns_invited_booking(self):
        handler = self.handler('GET', BOOKINGS + '?start=2026-12-01&end=2026-12-05')
        handler.headers['Authorization'] = 'Bearer ' + self.cfg['schedule']['token']
        with patch.object(phone.http.client, 'HTTPConnection') as connect:
            response = connect.return_value.getresponse.return_value
            response.status, response.getheader.return_value = 200, None
            target = dict(id=BOOKING, title='Target')
            response.read.return_value = json.dumps({'items': [dict(id=OTHER, title='Unrelated'), target]}).encode()
            handler.proxy()
            self.assertEqual(('127.0.0.1', self.cfg['schedulePort']), connect.call_args.args[:2])
            status, body = handler.reply.call_args.args[:2]
            self.assertEqual(200, status)
            self.assertEqual([target], json.loads(body)['items'])

    def test_calendar_write_requires_pilot_grant_and_redacts_conflicting_booking(self):
        origin = self.cfg['origin']
        token = self.cfg['schedule']['token']
        body = json.dumps(dict(expectedRevision=1, operationId=OTHER, startAtUtc='2026-12-02T06:15:00Z',
                               endAtUtc='2026-12-02T07:15:00Z', status='Confirmed')).encode()

        def put(booking=BOOKING, site=origin, grant=token, media='application/json'):
            handler = self.handler('PUT', BOOKINGS + '/' + booking)
            handler.headers['Origin'], handler.headers['Authorization'] = site, 'Bearer ' + grant
            handler.headers['Content-Type'], handler.headers['Content-Length'] = media, str(len(body))
            handler.rfile = io.BytesIO(body)
            handler.proxy()
            return handler.reply.call_args.args

        with patch.object(phone.http.client, 'HTTPConnection') as connect:
            self.assertEqual(404, put()[0])
            self.cfg['interactive'] = True
            self.assertEqual(404, put(booking=OTHER)[0])
            self.assertEqual(403, put(site=origin.replace('8443', '8444'))[0])
            self.assertEqual(401, put(grant=self.cfg['selection']['token'])[0])
            self.assertEqual(403, put(media='text/plain')[0])
            connect.assert_not_called()

            upstream = connect.return_value
            response = upstream.getresponse.return_value
            response.status, response.getheader.return_value = 409, None
            response.read.return_value = json.dumps(dict(code='TimeConflict', conflicts=[
                dict(bookingId=OTHER, title='Synthetic unrelated event', startAtUtc='2026-12-02T06:20:00Z')])).encode()
            status, public_body = put()[:2]
            self.assertEqual(('127.0.0.1', self.cfg['schedulePort']), connect.call_args.args[:2])
            upstream.request.assert_called_once_with('PUT', BOOKINGS + '/' + BOOKING, body=body,
                headers={'Authorization': 'Bearer ' + token, 'Content-Type': 'application/json'})
            self.assertEqual(409, status)
            self.assertEqual({'code': 'TimeConflict', 'conflicts': [{'title': '另一条预约'}]}, json.loads(public_body))

    def test_requires_existing_dedicated_nonpublic_serve_route(self):
        dns, port = 'demo.example.ts.net', '8443'
        state = dict(BackendState='Running', Self=dict(Online=True, HostName='demo', DNSName=dns + '.'),
                     TailscaleIPs=['100.64.0.10'],
                     CurrentTailnet=dict(MagicDNSSuffix='example.ts.net', MagicDNSEnabled=True), CertDomains=[dns])
        key = dns + ':' + port
        def route(target):
            return dict(TCP={port: {'HTTPS': True}}, Web={key: {'Handlers': {'/': {'Proxy': target}}}})
        correct = route('http://127.0.0.1:17003')
        with patch.object(phone, 'tailscale_json', side_effect=[state, correct]):
            self.assertEqual('https://' + key, phone.trusted_origin(self.cfg, True))
        for desc, responses in [('signed out', [dict(BackendState='NeedsLogin')]), ('unassigned', [state, {}]),
                                ('another service', [state, route('http://127.0.0.1:19999')]),
                                ('foreground listener', [state, {**correct, 'Foreground': {'other': correct}}]),
                                ('public funnel', [state, {**correct, 'AllowFunnel': {key: True}}])]:
            with self.subTest(desc=desc), patch.object(phone, 'tailscale_json', side_effect=responses):
                with self.assertRaises(phone.HandoffError):
                    phone.trusted_origin(self.cfg, True)


if __name__ == '__main__':
    unittest.main()
