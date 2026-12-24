package io.github.pedropasinn.mobilepad.bt

import android.annotation.SuppressLint
import android.bluetooth.BluetoothDevice
import android.bluetooth.BluetoothGatt
import android.bluetooth.BluetoothGattCallback
import android.bluetooth.BluetoothGattCharacteristic
import android.bluetooth.BluetoothGattDescriptor
import android.bluetooth.BluetoothGattServer
import android.bluetooth.BluetoothGattServerCallback
import android.bluetooth.BluetoothGattService
import android.bluetooth.BluetoothManager
import android.bluetooth.BluetoothProfile
import android.bluetooth.le.AdvertiseCallback
import android.bluetooth.le.AdvertiseData
import android.bluetooth.le.AdvertiseSettings
import android.content.Context
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.os.ParcelUuid
import android.util.Log
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap

/**
 * A Bluetooth LE controller (HID over GATT): publishes the services of a [BleIdentity], answers the host
 * and carries the reports. The host always opens the link; the phone only makes itself known.
 * All callbacks to [events] come on the main thread, except the reports.
 */
@SuppressLint("MissingPermission")
class BleHidServer(private val context: Context, private val identity: BleIdentity, private val events: Events) {

    interface Events {
        fun onAdvertising()
        fun onFailed(code: Int)
        fun onHost(device: BluetoothDevice, name: String?)
        fun onHostGone(device: BluetoothDevice)
        /** Already used with this controller: it may not subscribe again after reconnecting. */
        fun isKnown(device: BluetoothDevice): Boolean
        fun onRead(reportId: Int): ByteArray
        fun onWrite(reportId: Int, data: ByteArray)
    }

    private val manager = context.getSystemService(BluetoothManager::class.java)
    private val main = Handler(Looper.getMainLooper())
    private var server: BluetoothGattServer? = null
    private val waitingServices = ArrayDeque<BluetoothGattService>()
    private val inputs = HashMap<Int, BluetoothGattCharacteristic>()
    private val reportOf = HashMap<BluetoothGattCharacteristic, BleReport>()
    private val subscriptions = ConcurrentHashMap<String, MutableSet<Int>>()
    private val linked = ConcurrentHashMap<String, BluetoothDevice>()
    private var tuning: BluetoothGatt? = null
    @Volatile private var host: BluetoothDevice? = null
    private var advertising = false
    private var wantAdvertising = false

    fun start(): Boolean {
        val opened = manager?.openGattServer(context, callback) ?: return false
        server = opened
        waitingServices += listOf(information(), battery(), hid())
        addNext()
        return true
    }

    fun stop() {
        main.removeCallbacksAndMessages(null)
        wantAdvertising = false
        stopAdvertising()
        val s = server ?: return
        server = null
        tuning?.let { it.disconnect(); it.close() }
        tuning = null
        host?.let(s::cancelConnection)
        host = null
        runCatching { s.clearServices() }
        s.close()
    }

    /** Sends an input report to the host; false when there is none or the radio refused it. */
    fun send(reportId: Int, data: ByteArray): Boolean {
        val s = server ?: return false
        val device = host ?: return false
        val c = inputs[reportId] ?: return false
        return if (Build.VERSION.SDK_INT >= 33) s.notifyCharacteristicChanged(device, c, false, data) == 0
        else {
            @Suppress("DEPRECATION")
            synchronized(c) { c.value = data; s.notifyCharacteristicChanged(device, c, false) }
        }
    }

    // ---------------------------------------------------------------- services

    private fun uuid(short: Int) = UUID.fromString("%08x-0000-1000-8000-00805f9b34fb".format(short))

    private fun BluetoothGattService.value(short: Int): BluetoothGattCharacteristic =
        BluetoothGattCharacteristic(uuid(short), BluetoothGattCharacteristic.PROPERTY_READ, BluetoothGattCharacteristic.PERMISSION_READ).also { addCharacteristic(it) }

    private fun information() = BluetoothGattService(uuid(0x180A), BluetoothGattService.SERVICE_TYPE_PRIMARY).apply {
        value(MANUFACTURER); value(MODEL); value(PNP)
    }

    private fun battery() = BluetoothGattService(uuid(0x180F), BluetoothGattService.SERVICE_TYPE_PRIMARY).apply {
        value(BATTERY)
    }

    /** Everything here asks for encryption: that is what makes the host pair. */
    private fun hid() = BluetoothGattService(uuid(HID), BluetoothGattService.SERVICE_TYPE_PRIMARY).apply {
        val read = BluetoothGattCharacteristic.PERMISSION_READ_ENCRYPTED
        val write = BluetoothGattCharacteristic.PERMISSION_WRITE_ENCRYPTED
        val noAnswer = BluetoothGattCharacteristic.PROPERTY_WRITE_NO_RESPONSE
        addCharacteristic(BluetoothGattCharacteristic(uuid(HID_INFO), BluetoothGattCharacteristic.PROPERTY_READ, read))
        addCharacteristic(BluetoothGattCharacteristic(uuid(REPORT_MAP), BluetoothGattCharacteristic.PROPERTY_READ, read))
        addCharacteristic(BluetoothGattCharacteristic(uuid(CONTROL_POINT), noAnswer, write))
        for (r in identity.reports) {
            val properties = BluetoothGattCharacteristic.PROPERTY_READ or when (r.kind) {
                BleReport.Kind.INPUT -> BluetoothGattCharacteristic.PROPERTY_NOTIFY
                BleReport.Kind.OUTPUT -> BluetoothGattCharacteristic.PROPERTY_WRITE or noAnswer
                BleReport.Kind.FEATURE -> BluetoothGattCharacteristic.PROPERTY_WRITE
            }
            val c = BluetoothGattCharacteristic(uuid(REPORT), properties, if (r.kind == BleReport.Kind.INPUT) read else read or write)
            if (r.kind == BleReport.Kind.INPUT) {
                c.addDescriptor(BluetoothGattDescriptor(uuid(SUBSCRIPTION), read or write))
                inputs[r.id] = c
            }
            c.addDescriptor(BluetoothGattDescriptor(uuid(REPORT_REFERENCE), read))
            reportOf[c] = r
            addCharacteristic(c)
        }
    }

    /** One service at a time: Android refuses a second one before the first is in place. */
    private fun addNext() {
        val s = server ?: return
        val next = waitingServices.removeFirstOrNull()
        if (next != null) { if (!s.addService(next)) events.onFailed(-1) }
        else { wantAdvertising = true; advertise() }
    }

    // ---------------------------------------------------------------- making itself known

    fun advertise() {
        val s = manager?.adapter?.bluetoothLeAdvertiser
        if (s == null) { events.onFailed(-2); return }
        if (advertising || host != null) return
        advertising = true
        s.startAdvertising(
            AdvertiseSettings.Builder().setAdvertiseMode(AdvertiseSettings.ADVERTISE_MODE_LOW_LATENCY).setConnectable(true)
                .setTxPowerLevel(AdvertiseSettings.ADVERTISE_TX_POWER_HIGH).build(),
            AdvertiseData.Builder().addServiceUuid(ParcelUuid(uuid(HID))).build(),
            AdvertiseData.Builder().setIncludeDeviceName(true).build(),
            advertiser,
        )
    }

    private fun stopAdvertising() {
        if (!advertising) return
        advertising = false
        runCatching { manager?.adapter?.bluetoothLeAdvertiser?.stopAdvertising(advertiser) }
    }

    private val advertiser = object : AdvertiseCallback() {
        override fun onStartSuccess(settings: AdvertiseSettings) {
            Log.i(TAG, "advertising as ${identity.model}")
            main.post { if (server != null) events.onAdvertising() }
        }

        override fun onStartFailure(errorCode: Int) {
            Log.w(TAG, "advertising failed: $errorCode")
            advertising = false
            main.post { if (server != null) events.onFailed(errorCode) }
        }
    }

    // ---------------------------------------------------------------- the host

    /** Any LE device of the phone (a watch, earbuds) shows up here: only one that listens to the reports is a host. */
    private fun becomeHost(device: BluetoothDevice) = main.post {
        if (server == null || host != null || linked[device.address] == null) return@post
        host = device
        stopAdvertising()
        Log.i(TAG, "host ${device.address}")
        tune(device)
        events.onHost(device, runCatching { device.name }.getOrNull())
    }

    /** The host decides how often the two radios meet, and usually picks 30-50 ms: this asks for ~11-15. */
    private fun tune(device: BluetoothDevice) {
        tuning = device.connectGatt(context, false, object : BluetoothGattCallback() {
            override fun onConnectionStateChange(gatt: BluetoothGatt, status: Int, newState: Int) {
                if (newState == BluetoothProfile.STATE_CONNECTED) Log.i(TAG, "fast link asked: ${gatt.requestConnectionPriority(BluetoothGatt.CONNECTION_PRIORITY_HIGH)}")
            }
        }, BluetoothDevice.TRANSPORT_LE)
    }

    private val callback = object : BluetoothGattServerCallback() {
        override fun onServiceAdded(status: Int, service: BluetoothGattService) {
            Log.i(TAG, "service ${service.uuid.toString().substring(4, 8)} -> $status")
            main.post { if (status == 0) addNext() else events.onFailed(status) }
        }

        override fun onConnectionStateChange(device: BluetoothDevice, status: Int, newState: Int) {
            Log.i(TAG, "link ${device.address} -> $newState ($status)")
            if (newState == BluetoothProfile.STATE_CONNECTED) {
                linked[device.address] = device
                // A computer that remembers the subscription does not repeat it.
                if (events.isKnown(device) && device.bondState == BluetoothDevice.BOND_BONDED) {
                    inputs.keys.let { subscriptions.getOrPut(device.address) { ConcurrentHashMap.newKeySet() }.addAll(it) }
                    main.postDelayed({ becomeHost(device) }, REMEMBERED_MS)
                }
                return
            }
            linked.remove(device.address)
            subscriptions.remove(device.address)
            main.post {
                if (host?.address != device.address) return@post
                host = null
                tuning?.close()
                tuning = null
                events.onHostGone(device)
                if (wantAdvertising) advertise()
            }
        }

        override fun onCharacteristicReadRequest(device: BluetoothDevice, requestId: Int, offset: Int, characteristic: BluetoothGattCharacteristic) {
            val value = when (shortOf(characteristic.uuid)) {
                HID_INFO -> byteArrayOf(0x11, 0x01, 0x00, 0x03) // HID 1.11, no country, wakes the host, always connectable
                REPORT_MAP -> identity.descriptor
                MANUFACTURER -> identity.manufacturer.toByteArray()
                MODEL -> identity.model.toByteArray()
                PNP -> pnp(identity)
                BATTERY -> byteArrayOf(100)
                REPORT -> reportOf[characteristic]?.let { if (it.kind == BleReport.Kind.OUTPUT) ByteArray(1) else read(device, it.id, offset) } ?: ByteArray(0)
                else -> ByteArray(0)
            }
            answer(device, requestId, offset, value)
        }

        /** A value longer than one packet is read in pieces: they must all come from the same report. */
        private var reading: Triple<String, Int, ByteArray>? = null
        private fun read(device: BluetoothDevice, id: Int, offset: Int): ByteArray {
            reading?.takeIf { offset > 0 && it.first == device.address && it.second == id }?.let { return it.third }
            return events.onRead(id).also { reading = Triple(device.address, id, it) }
        }

        override fun onCharacteristicWriteRequest(device: BluetoothDevice, requestId: Int, characteristic: BluetoothGattCharacteristic, preparedWrite: Boolean, responseNeeded: Boolean, offset: Int, value: ByteArray) {
            if (responseNeeded) server?.sendResponse(device, requestId, BluetoothGatt.GATT_SUCCESS, offset, value)
            if (!preparedWrite) reportOf[characteristic]?.let { events.onWrite(it.id, value) }
        }

        override fun onDescriptorReadRequest(device: BluetoothDevice, requestId: Int, offset: Int, descriptor: BluetoothGattDescriptor) {
            val report = reportOf[descriptor.characteristic]
            val value = when {
                report == null -> ByteArray(2)
                shortOf(descriptor.uuid) == REPORT_REFERENCE -> byteArrayOf(report.id.toByte(), report.kind.code.toByte())
                else -> byteArrayOf(if (subscriptions[device.address]?.contains(report.id) == true) 1 else 0, 0)
            }
            answer(device, requestId, offset, value)
        }

        override fun onDescriptorWriteRequest(device: BluetoothDevice, requestId: Int, descriptor: BluetoothGattDescriptor, preparedWrite: Boolean, responseNeeded: Boolean, offset: Int, value: ByteArray) {
            if (responseNeeded) server?.sendResponse(device, requestId, BluetoothGatt.GATT_SUCCESS, offset, value)
            val report = reportOf[descriptor.characteristic] ?: return
            if (shortOf(descriptor.uuid) != SUBSCRIPTION) return
            val on = value.isNotEmpty() && value[0].toInt() and 1 != 0
            val mine = subscriptions.getOrPut(device.address) { ConcurrentHashMap.newKeySet() }
            if (on) { mine += report.id; becomeHost(device) } else mine -= report.id
        }

        private fun answer(device: BluetoothDevice, requestId: Int, offset: Int, value: ByteArray) {
            val part = if (offset >= value.size) ByteArray(0) else value.copyOfRange(offset, value.size)
            server?.sendResponse(device, requestId, BluetoothGatt.GATT_SUCCESS, offset, part)
        }
    }

    private fun shortOf(uuid: UUID) = (uuid.mostSignificantBits ushr 32).toInt()

    companion object {
        private const val TAG = "BleHidServer"
        private const val REMEMBERED_MS = 1_500L

        private const val HID = 0x1812
        private const val HID_INFO = 0x2A4A
        private const val REPORT_MAP = 0x2A4B
        private const val CONTROL_POINT = 0x2A4C
        private const val REPORT = 0x2A4D
        private const val MANUFACTURER = 0x2A29
        private const val MODEL = 0x2A24
        private const val PNP = 0x2A50
        private const val BATTERY = 0x2A19
        private const val SUBSCRIPTION = 0x2902
        private const val REPORT_REFERENCE = 0x2908

        /** Who made it: 2 = the number comes from the USB list, then maker, product and version. */
        internal fun pnp(i: BleIdentity) = byteArrayOf(
            2, i.vendorId.toByte(), (i.vendorId shr 8).toByte(), i.productId.toByte(), (i.productId shr 8).toByte(),
            i.version.toByte(), (i.version shr 8).toByte(),
        )
    }
}
