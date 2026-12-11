using UnityEngine;

namespace Orcos4.Characters
{
    public class WeaponSocketManager : MonoBehaviour
    {
        [Header("Swappable Weapon Sockets")]
        public Transform rightHandSocket;
        public Transform leftHandSocket;
        public Transform backSocket;

        private GameObject _currentRightWeapon;
        private GameObject _currentLeftWeapon;

        public GameObject CurrentRightWeapon => _currentRightWeapon;
        public GameObject CurrentLeftWeapon => _currentLeftWeapon;

        private void Awake()
        {
            AutoBindSockets();
        }

        public void AutoBindSockets()
        {
            if (rightHandSocket == null) rightHandSocket = FindChildRecursive(transform, "WeaponSocket_R");
            if (leftHandSocket == null) leftHandSocket = FindChildRecursive(transform, "WeaponSocket_L");
            if (backSocket == null) backSocket = FindChildRecursive(transform, "BackSocket");

            if (rightHandSocket == null)
            {
                var fallback = new GameObject("WeaponSocket_R_Fallback");
                fallback.transform.SetParent(transform, false);
                var cc = GetComponent<CharacterController>();
                float h = cc != null ? cc.height : 1.80f;
                fallback.transform.localPosition = new Vector3(0.32f, h * 0.56f, 0.24f);
                fallback.transform.localRotation = Quaternion.identity;
                rightHandSocket = fallback.transform;
            }
        }

        public GameObject EquipRightHand(GameObject weaponPrefab)
        {
            return EquipRightHand(weaponPrefab, Vector3.zero, Vector3.zero);
        }

        public GameObject EquipRightHand(GameObject weaponPrefab, Vector3 localPosOffset, Vector3 localEulerOffset)
        {
            AutoBindSockets();
            if (_currentRightWeapon != null)
            {
                Destroy(_currentRightWeapon);
                _currentRightWeapon = null;
            }

            if (weaponPrefab == null || rightHandSocket == null) return null;

            _currentRightWeapon = Instantiate(weaponPrefab, rightHandSocket);
            _currentRightWeapon.transform.localPosition = localPosOffset;
            _currentRightWeapon.transform.localRotation = Quaternion.Euler(localEulerOffset);
            return _currentRightWeapon;
        }

        public GameObject EquipLeftHand(GameObject weaponPrefab)
        {
            return EquipLeftHand(weaponPrefab, Vector3.zero, Vector3.zero);
        }

        public GameObject EquipLeftHand(GameObject weaponPrefab, Vector3 localPosOffset, Vector3 localEulerOffset)
        {
            AutoBindSockets();
            if (_currentLeftWeapon != null)
            {
                Destroy(_currentLeftWeapon);
                _currentLeftWeapon = null;
            }

            if (weaponPrefab == null || leftHandSocket == null) return null;

            _currentLeftWeapon = Instantiate(weaponPrefab, leftHandSocket);
            _currentLeftWeapon.transform.localPosition = localPosOffset;
            _currentLeftWeapon.transform.localRotation = Quaternion.Euler(localEulerOffset);
            return _currentLeftWeapon;
        }

        public void UnequipAll()
        {
            if (_currentRightWeapon != null) Destroy(_currentRightWeapon);
            if (_currentLeftWeapon != null) Destroy(_currentLeftWeapon);
            _currentRightWeapon = null;
            _currentLeftWeapon = null;
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null) return null;
            foreach (Transform child in root)
            {
                if (child.name == targetName) return child;
                Transform found = FindChildRecursive(child, targetName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
