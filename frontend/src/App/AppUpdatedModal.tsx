import React, { useCallback } from 'react';
import Modal from 'Components/Modal/Modal';
import { rememberForkVersion } from 'Utilities/State/forkUpgradeNotice';
import { useAppValues } from './appStore';
import AppUpdatedModalContent from './AppUpdatedModalContent';

interface AppUpdatedModalProps {
  isOpen: boolean;
}

function AppUpdatedModal(props: AppUpdatedModalProps) {
  const { isOpen } = props;
  const { version } = useAppValues('version');

  const handleModalClose = useCallback(() => {
    if (window.Sonarr.isForkPackage) {
      rememberForkVersion(
        version,
        window.Sonarr.urlBase,
        () => window.localStorage
      );
    }

    location.reload();
  }, [version]);

  return (
    <Modal
      isOpen={isOpen}
      closeOnBackgroundClick={false}
      onModalClose={handleModalClose}
    >
      <AppUpdatedModalContent onModalClose={handleModalClose} />
    </Modal>
  );
}

export default AppUpdatedModal;
