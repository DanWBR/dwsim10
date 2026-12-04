## The connection to DWSIM: one JSON object per line over a TCP socket. DWSIM passes the port and
## a token on the command line (after "--"), and the window says hello with the token and then gets
## the scene and its changes. A field station connects to the DWSIM of another computer instead
## ("--connect=host:port", or the connect panel with "--field"), says hello with the station's
## password and the operator's name, and gets the role "field" in the welcome. A screen of the
## control room does the same at the screens' port ("--view") and gets the role "view". Over the
## network the link may speak TLS ("--tls"): with "--tls-cert=link.crt" the window checks DWSIM's
## certificate; without it the link is encrypted but the certificate is not checked. Without a port
## the window runs on its own (see main.gd).
class_name DwsimLink
extends Node

signal message_received(message: Dictionary)
signal state_changed(state: String)

const VERSION := 1
## The name in DWSIM's certificate that the window checks (LinkTls.HostName).
const TLS_HOST := "dwsim-3d-link"

var host := "127.0.0.1"
var port := 0
var token := ""
## The name of the operator at a field station, or of a screen, which DWSIM writes in the journal.
var station_name := ""
## "window" for the 3D window of DWSIM's own computer, "field" for a field station, "view" for a screen (from the welcome).
var role := "window"
var state := "offline"
## Whether the link speaks TLS, and the certificate it checks DWSIM against ("" for none).
var use_tls := false
var tls_cert_path := ""

var _peer := StreamPeerTCP.new()
var _tls: StreamPeerTLS = null
var _buffer := PackedByteArray()
var _greeted := false


func _ready() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--dwsim-port="):
			port = int(arg.get_slice("=", 1))
		elif arg.begins_with("--dwsim-token="):
			token = arg.get_slice("=", 1)
		elif arg.begins_with("--connect="):
			var to := arg.get_slice("=", 1)
			var colon := to.rfind(":")
			if colon > 0:
				host = to.substr(0, colon)
				port = int(to.substr(colon + 1))
			else:
				host = to
		elif arg.begins_with("--password="):
			token = arg.get_slice("=", 1)
		elif arg.begins_with("--station-name="):
			station_name = arg.get_slice("=", 1)
		elif arg == "--tls":
			use_tls = true
		elif arg.begins_with("--tls-cert="):
			tls_cert_path = arg.get_slice("=", 1)
			use_tls = true
	if port > 0 and token != "":
		_open()


func _open() -> void:
	_peer = StreamPeerTCP.new()
	_tls = null
	_buffer = PackedByteArray()
	_greeted = false
	var err := _peer.connect_to_host(host, port)
	_set_state("connecting" if err == OK else "failed")


## Connects to the field station or the screens of DWSIM on another computer.
func connect_to(to_host: String, to_port: int, password: String, name: String, tls: bool = false) -> void:
	if _peer.get_status() == StreamPeerTCP.STATUS_CONNECTED:
		_peer.disconnect_from_host()
	host = to_host
	port = to_port
	token = password
	station_name = name
	use_tls = tls or tls_cert_path != ""
	_open()


func is_field() -> bool:
	return role == "field"


func is_view() -> bool:
	return role == "view"


## Whether the link is encrypted, and whether DWSIM's certificate was checked.
func tls_text() -> String:
	if not use_tls:
		return ""
	return tr("TLS, certificate checked") if tls_cert_path != "" else tr("TLS, certificate not checked")


## The stream the messages go through: the TLS one over the socket, or the socket itself.
func _stream() -> StreamPeer:
	return _tls if _tls != null else _peer


func _process(_delta: float) -> void:
	if port <= 0:
		return
	_peer.poll()
	match _peer.get_status():
		StreamPeerTCP.STATUS_CONNECTED:
			if use_tls and not _handshake():
				return
			if not _greeted:
				_greeted = true
				var hello := {"type": "hello", "token": token, "version": VERSION}
				if station_name != "":
					hello["name"] = station_name
				send(hello)
				_set_state("connected")
			var s := _stream()
			var available := s.get_available_bytes()
			if available > 0:
				var got := s.get_partial_data(available)
				if got[0] == OK:
					_buffer.append_array(got[1])
					_drain()
		StreamPeerTCP.STATUS_ERROR:
			_lost()
		StreamPeerTCP.STATUS_NONE:
			if _greeted:
				_lost()


## Starts and drives the TLS handshake; true once the link may talk.
func _handshake() -> bool:
	if _tls == null:
		var options: TLSOptions
		if tls_cert_path != "":
			var cert := X509Certificate.new()
			if cert.load(tls_cert_path) != OK:
				push_warning("DWSIM link: could not read the certificate " + tls_cert_path)
				_fail()
				return false
			options = TLSOptions.client(cert, TLS_HOST)
		else:
			options = TLSOptions.client_unsafe()
		_tls = StreamPeerTLS.new()
		if _tls.connect_to_stream(_peer, TLS_HOST, options) != OK:
			_fail()
			return false
	_tls.poll()
	match _tls.get_status():
		StreamPeerTLS.STATUS_CONNECTED:
			return true
		StreamPeerTLS.STATUS_HANDSHAKING:
			return false
		_:
			# a certificate that is not DWSIM's, or no TLS at the other end
			_fail()
			return false


## The last message the window sent or tried to send (the self-tests read it offline).
var last_sent: Dictionary = {}


func send(message: Dictionary) -> void:
	last_sent = message
	if _peer.get_status() != StreamPeerTCP.STATUS_CONNECTED:
		return
	if use_tls and (_tls == null or _tls.get_status() != StreamPeerTLS.STATUS_CONNECTED):
		return
	_stream().put_data((JSON.stringify(message) + "\n").to_utf8_buffer())


func close() -> void:
	send({"type": "bye"})
	if _tls != null:
		_tls.disconnect_from_stream()
	_peer.disconnect_from_host()
	port = 0
	_set_state("closed")


func _drain() -> void:
	while true:
		var end := _buffer.find(10)
		if end < 0:
			return
		var line := _buffer.slice(0, end).get_string_from_utf8()
		_buffer = _buffer.slice(end + 1)
		var parsed = JSON.parse_string(line)
		if parsed is Dictionary:
			message_received.emit(parsed)


func _fail() -> void:
	port = 0
	_peer.disconnect_from_host()
	_set_state("failed")


func _lost() -> void:
	port = 0
	_set_state("closed")


func _set_state(s: String) -> void:
	state = s
	state_changed.emit(s)
